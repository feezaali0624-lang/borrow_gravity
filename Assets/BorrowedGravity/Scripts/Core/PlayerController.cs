using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity
{
    /// <summary>Keyboard bindings for one player on a shared keyboard.</summary>
    [Serializable]
    public class PlayerKeys
    {
        public Key up = Key.W, down = Key.S, left = Key.A, right = Key.D;
        public Key jump = Key.Space, jumpAlt = Key.None;
        public Key power = Key.E, powerAlt = Key.None;
        [Tooltip("Second power (solo play: nullify).")]
        public Key power2 = Key.Q;

        /// <summary>True if the key is held on any connected keyboard (so a second USB keyboard also works).</summary>
        public static bool Held(Key k)
        {
            if (k == Key.None) return false;
            foreach (var d in InputSystem.devices)
                if (d is Keyboard kb && kb.enabled && kb[k].isPressed) return true;
            return false;
        }

        public static bool Pressed(Key k)
        {
            if (k == Key.None) return false;
            foreach (var d in InputSystem.devices)
                if (d is Keyboard kb && kb.enabled && kb[k].wasPressedThisFrame) return true;
            return false;
        }

        public static bool Released(Key k)
        {
            if (k == Key.None) return false;
            foreach (var d in InputSystem.devices)
                if (d is Keyboard kb && kb.enabled && kb[k].wasReleasedThisFrame) return true;
            return false;
        }

        public Vector2 ReadMove()
        {
            var m = new Vector2((Held(right) ? 1 : 0) - (Held(left) ? 1 : 0),
                                (Held(up) ? 1 : 0) - (Held(down) ? 1 : 0));
            return m.sqrMagnitude > 1f ? m.normalized : m;
        }

        public bool JumpPressed() => Pressed(jump) || Pressed(jumpAlt);
        public bool PowerPressed() => Pressed(power) || Pressed(powerAlt);
        public bool PowerHeld() => Held(power) || Held(powerAlt);
        public bool PowerReleased() => Released(power) || Released(powerAlt);
    }

    /// <summary>
    /// Rigidbody astronaut. "Up" follows the local gravity, so players can stand on floors, walls, ceilings and rings.
    /// Input is camera-relative: Left/Right move along the screen, Up/Down move into the screen (or up a wall).
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(GravityAffected))]
    public class PlayerController : MonoBehaviour
    {
        public int playerIndex;
        public string displayName = "A";
        public Color color = Color.white;
        public PlayerKeys keys = new PlayerKeys();

        [Header("Movement")]
        public float moveSpeed = 6f;
        public float acceleration = 60f;
        public float airAcceleration = 35f;
        public float jumpVelocity = 10f;
        public float jumpBufferTime = 0.15f;
        public float coyoteTime = 0.1f;
        [Tooltip("Extra jumps in the air (1 = double jump).")]
        public int airJumps = 1;
        [Tooltip("Strength of an air jump compared to the first one.")]
        public float airJumpScale = 0.9f;
        public float groundCheckDistance = 0.15f;
        public float turnSpeed = 12f;
        public LayerMask groundMask = ~0;
        public float respawnGrace = 1.2f;

        [Header("Solid movement (first-person stages)")]
        [Tooltip("Sweep the capsule ahead each step and slide along walls instead of pushing into them.")]
        public bool sweepWalls;
        [Tooltip("Ledges up to this height are stepped onto while walking (0 = off).")]
        public float stepHeight;
        [Tooltip("Keep the feet on stairs and down-slopes instead of skipping off them.")]
        public bool snapToGround;

        public bool InputEnabled { get; set; } = true;
        /// <summary>Set by powers that need the player to stand still (e.g. steering a nullified object).</summary>
        public bool MovementLocked { get; set; }
        public bool IsGrounded { get; private set; }
        public Collider GroundCollider { get; private set; }
        public Vector3 Facing { get; private set; } = Vector3.right;
        public Vector3 Up => grav != null ? grav.Up : Vector3.up;
        public Vector2 RawMove { get; private set; }
        public Vector3 MoveDirection { get; private set; }
        /// <summary>True while pushing / holding the engine carrier (or any Pushable) this frame.</summary>
        public bool IsPushing => Time.time - lastPushTime < 0.15f;
        /// <summary>Set each physics step by EngineCarry while this player holds an end of the engine.</summary>
        public float CarryingUntil { get; set; }
        public bool IsCarrying => Time.time < CarryingUntil;
        /// <summary>Movement multiplier while carrying (1 = free).</summary>
        public float CarryLoad { get; set; } = 1f;
        public bool CanBeHurt => Time.time >= invulnerableUntil;
        /// <summary>The speed of the moving platform under this player (zero on still ground or in the air).</summary>
        public Vector3 CarryVelocity { get; private set; }
        /// <summary>Joining device: whether the host says this player is walking on their own (see SetRemoteFlags).</summary>
        public bool RemoteWalking { get; private set; }
        public float LastRespawnTime { get; private set; } = -10f;
        public event Action<PlayerController> Respawned;

        Rigidbody rb;
        CapsuleCollider col;
        GravityAffected grav;
        Camera cam, camRigOf;
        CoopCamera camRig;
        int airJumpsLeft;
        float jumpBuffer, lastGroundedTime = -1f, invulnerableUntil, stunnedUntil, lastPushTime = -1f;
        Vector3 spawnPosition;
        readonly RaycastHit[] hits = new RaycastHit[8];

        // moving-platform carry
        Transform carryTransform;
        Vector3 carryLocalPoint, carryWorldPoint;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            col = GetComponent<CapsuleCollider>();
            grav = GetComponent<GravityAffected>();
            grav.isPlayer = true;
            rb.useGravity = false;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            col.material = new PhysicsMaterial("PlayerFrictionless")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            spawnPosition = transform.position;
            Facing = transform.forward;
        }

        void OnEnable() => Players.Register(this);
        void OnDisable() => Players.Unregister(this);

        /// <summary>Online: the keyboard only drives this device's own player (the other one is driven over the network).</summary>
        bool KeyboardDrives => !NetSession.Online || playerIndex == NetSession.LocalPlayer;

        /// <summary>Online each device has one player, so the other player's keys (arrows / R-Ctrl / R-Shift) work too;
        /// solo, the one astronaut also moves with the arrows (Enter / R-Ctrl jump, R-Shift gravity, / freeze).</summary>
        PlayerKeys AltKeys => NetSession.Online
            ? (playerIndex == NetSession.LocalPlayer ? Players.Get(1 - playerIndex)?.keys : null)
            : (GameFlow.Solo && playerIndex == 0 ? SoloArrows : null);

        static readonly PlayerKeys SoloArrows = new PlayerKeys
        {
            up = Key.UpArrow, down = Key.DownArrow, left = Key.LeftArrow, right = Key.RightArrow,
            jump = Key.RightCtrl, jumpAlt = Key.Enter, power = Key.RightShift, power2 = Key.Slash
        };

        /// <summary>Joining phone: the host simulates this player; mirror its pose flags for the suit animation.</summary>
        public void SetRemoteFlags(bool pushing, bool carrying, bool walking)
        {
            RemoteWalking = walking;
            if (pushing) lastPushTime = Time.time;
            if (carrying) CarryingUntil = Time.time + 0.3f;
        }

        void Update()
        {
            if (NetSession.IsClient) return;
            if (ViewCamera != null) cam = ViewCamera;
            if (cam == null) cam = Camera.main;
            var stage = StageManager.Instance;
            if (!InputEnabled || (stage != null && stage.isActiveAndEnabled && stage.MissionShowing))
            {
                RawMove = Vector2.zero;
                return;
            }
            var alt = AltKeys;
            RawMove = Vector2.ClampMagnitude((KeyboardDrives ? keys.ReadMove() : Vector2.zero) + (alt != null ? alt.ReadMove() : Vector2.zero)
                                             + VirtualInput.Move(playerIndex), 1f);
            // age the buffer before (re)filling it, so a long frame can't eat a press before FixedUpdate sees it
            jumpBuffer -= Time.deltaTime;
            if (!MovementLocked && ((KeyboardDrives && keys.JumpPressed()) || (alt != null && alt.JumpPressed()) || VirtualInput.JumpPressed(playerIndex)))
                jumpBuffer = jumpBufferTime;
        }

        // power button state from keyboard or on-screen controls
        public bool PowerPressed() => InputEnabled && ((KeyboardDrives && keys.PowerPressed()) || (AltKeys?.PowerPressed() ?? false) || VirtualInput.PowerPressed(playerIndex));
        public bool PowerHeld() => InputEnabled && ((KeyboardDrives && keys.PowerHeld()) || (AltKeys?.PowerHeld() ?? false) || VirtualInput.PowerHeld(playerIndex));
        public bool PowerReleased() => (KeyboardDrives && keys.PowerReleased()) || (AltKeys?.PowerReleased() ?? false) || VirtualInput.PowerReleased(playerIndex);

        // second power button (solo play: nullify on Q / the second on-screen power button)
        public bool Power2Pressed() => InputEnabled && ((KeyboardDrives && PlayerKeys.Pressed(keys.power2)) || (AltKeys != null && PlayerKeys.Pressed(AltKeys.power2)) || VirtualInput.Power2Pressed(playerIndex));
        public bool Power2Held() => InputEnabled && ((KeyboardDrives && PlayerKeys.Held(keys.power2)) || (AltKeys != null && PlayerKeys.Held(AltKeys.power2)) || VirtualInput.Power2Held(playerIndex));
        public bool Power2Released() => (KeyboardDrives && PlayerKeys.Released(keys.power2)) || (AltKeys != null && PlayerKeys.Released(AltKeys.power2)) || VirtualInput.Power2Released(playerIndex);

        /// <summary>The camera that shows this player (its own split-screen camera when there is one).</summary>
        public Camera ViewCamera { get; set; }

        /// <summary>Host, online: the direction the other phone's camera faces for this player (its stick is relative to it).</summary>
        public Vector3 RemoteViewForward { get; set; }

        /// <summary>
        /// Camera-relative movement axes on the plane perpendicular to "up": forward is where the (third-person) camera
        /// looks, right is to its side — on floors, walls and ceilings alike.
        /// </summary>
        public void GetMoveAxes(Vector3 up, out Vector3 right, out Vector3 forward)
        {
            Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.right;
            if (NetSession.IsHost && playerIndex != NetSession.LocalPlayer && RemoteViewForward.sqrMagnitude > 0.01f) camFwd = RemoteViewForward;
            Vector3 camUp = cam != null ? cam.transform.up : Vector3.up;
            forward = Vector3.ProjectOnPlane(camFwd, up);
            // camera looking straight along "up" (e.g. just after a gravity flip): use its up vector instead
            if (forward.sqrMagnitude < 0.04f) forward = Vector3.ProjectOnPlane(camUp, up);
            forward.Normalize();
            right = Vector3.Cross(up, forward).normalized;
            // upside down (ceiling), the cross product points right-to-left on screen: keep "right" the screen's right
            Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
            if (Vector3.Dot(right, camRight) < -0.1f) right = -right;
            // side view: keep sideways moves on the level's lane, or the camera's look-ahead turn and downward tilt
            // steer you off narrow walkways (rings, hex steps) — especially when gravity is tilted
            if (cam != null && cam != camRigOf) { camRigOf = cam; camRig = cam.GetComponent<CoopCamera>(); }
            if (cam != null && camRig != null && camRig.SideFraming)
            {
                Vector3 flat = Vector3.ProjectOnPlane(right, camRig.SideDepthAxis);
                if (flat.sqrMagnitude > 0.04f) right = flat.normalized;
            }
        }

        void FixedUpdate()
        {
            if (NetSession.IsClient) return;
            float dt = Time.fixedDeltaTime;
            Vector3 up = Up;
            CheckGround(up);
            if (IsGrounded) { lastGroundedTime = Time.time; airJumpsLeft = airJumps; }
            Unstick(up, dt);
            Vector3 carry = ComputeCarry();
            CarryVelocity = carry;

            GetMoveAxes(up, out var right, out var fwd);
            Vector2 input = MovementLocked || Time.time < stunnedUntil ? Vector2.zero : RawMove;
            Vector3 moveDir = right * input.x + fwd * input.y;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            MoveDirection = moveDir;

            Vector3 v = rb.linearVelocity;
            float vUp = Vector3.Dot(v, up);
            Vector3 vPlane = v - up * vUp;
            Vector3 carryPlane = Vector3.ProjectOnPlane(carry, up);
            float speed = moveSpeed * (IsCarrying ? CarryLoad : 1f);
            Vector3 target = moveDir * speed + (IsGrounded ? carryPlane : Vector3.zero);
            float accel = IsGrounded ? acceleration : airAcceleration;
            if (Time.time < stunnedUntil) accel = 4f;
            vPlane = Vector3.MoveTowards(vPlane, target, accel * dt);

            if (IsGrounded && jumpBuffer <= 0f)
            {
                // stick to platforms that move along "up" (lifts) instead of bouncing on them
                float carryUp = Vector3.Dot(carry, up);
                if (Mathf.Abs(carryUp) > 0.01f && vUp <= carryUp + 0.5f) vUp = carryUp;
            }

            if (jumpBuffer > 0f && Time.time - lastGroundedTime <= coyoteTime && !MovementLocked)
            {
                vUp = jumpVelocity + Mathf.Max(0f, Vector3.Dot(carry, up));
                jumpBuffer = 0f;
                lastGroundedTime = -1f;
                IsGrounded = false;
                Sfx.Play(SfxId.Jump, 0.35f);
            }
            else if (jumpBuffer > 0f && airJumpsLeft > 0 && !MovementLocked && !IsGrounded)
            {
                // double jump: a second push in the air (never weaker than the current rise)
                vUp = Mathf.Max(vUp, jumpVelocity * airJumpScale);
                jumpBuffer = 0f;
                airJumpsLeft--;
                Sfx.Play(SfxId.Jump, 0.3f, 1.25f);
            }
            bool jumped = vUp > 0.5f && !IsGrounded;
            if (sweepWalls) vPlane = SlideAlongWalls(vPlane, up, dt);
            if (stepHeight > 0f && IsGrounded && !jumped && moveDir.sqrMagnitude > 0.01f) TryStepUp(vPlane, up, dt);
            if (snapToGround && !IsGrounded && wasGrounded && !jumped && vUp <= 0.01f && jumpBuffer <= 0f)
            {
                // walked off a stair edge or down a slope: pull the feet back onto the ground just below
                float half = col.height * 0.5f - col.radius;
                Vector3 centre = transform.TransformPoint(col.center);
                if (Physics.SphereCast(centre, col.radius * 0.9f, -up, out var snap, half + 0.45f, groundMask, QueryTriggerInteraction.Ignore)
                    && Vector3.Dot(snap.normal, up) > 0.6f && snap.collider.attachedRigidbody != rb)
                {
                    float gap = snap.distance - half;
                    if (gap > 0.02f) { rb.position -= up * Mathf.Min(gap, 0.4f); IsGrounded = true; }
                }
            }
            wasGrounded = IsGrounded;
            rb.linearVelocity = vPlane + up * vUp;

            if (moveDir.sqrMagnitude > 0.01f) Facing = moveDir.normalized;
            else Facing = Vector3.ProjectOnPlane(Facing, up).sqrMagnitude > 0.01f ? Vector3.ProjectOnPlane(Facing, up).normalized : right;
            var targetRot = Quaternion.LookRotation(Facing, up);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRot, 1f - Mathf.Exp(-turnSpeed * dt)));
        }

        bool wasGrounded;
        float wedgedFor, blockedFor;

        /// <summary>
        /// Safety net against getting stuck on level geometry. (1) Resting on two edges (between props, on a rail)
        /// leaves the capsule still but "not grounded", so it couldn't jump out: after a moment it counts as ground.
        /// (2) Pushing a direction without moving for a while: if the capsule is sunk into a collider, push it out.
        /// </summary>
        void Unstick(Vector3 up, float dt)
        {
            Vector3 v = rb.linearVelocity;
            float vUp = Vector3.Dot(v, up);
            bool gravityOn = grav == null || !grav.IsWeightless;
            if (!IsGrounded && gravityOn && Mathf.Abs(vUp) < 0.35f)
            {
                wedgedFor += dt;
                if (wedgedFor > 0.2f) { lastGroundedTime = Time.time; airJumpsLeft = airJumps; }
            }
            else wedgedFor = 0f;

            bool pushing = RawMove.sqrMagnitude > 0.25f && Vector3.ProjectOnPlane(v, up).sqrMagnitude < 0.09f;
            blockedFor = pushing ? blockedFor + dt : 0f;
            if (blockedFor > 0.4f) { blockedFor = 0f; Depenetrate(); }
        }

        void Depenetrate()
        {
            CapsulePoints(Vector3.zero, 0f, out var a, out var b, out float r);
            int n = Physics.OverlapCapsuleNonAlloc(a, b, r, overlap, groundMask, QueryTriggerInteraction.Ignore);
            Vector3 push = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                var o = overlap[i];
                if (o == col || o.attachedRigidbody == rb) continue;
                if (Physics.ComputePenetration(col, rb.position, rb.rotation, o, o.transform.position, o.transform.rotation, out var dir, out float dist))
                    push += dir * (dist + 0.01f);
            }
            if (push.sqrMagnitude > 1e-6f) rb.position += Vector3.ClampMagnitude(push, 0.5f);
        }

        readonly RaycastHit[] sweepHits = new RaycastHit[8];
        readonly Collider[] overlap = new Collider[8];

        void CapsulePoints(Vector3 offset, float shrink, out Vector3 a, out Vector3 b, out float radius)
        {
            Vector3 up = Up;
            radius = col.radius - shrink;
            float half = Mathf.Max(0f, col.height * 0.5f - col.radius);
            Vector3 c = transform.TransformPoint(col.center) + offset;
            a = c + up * half;
            b = c - up * half;
        }

        /// <summary>
        /// Removes the part of the planar velocity that would drive the capsule into a wall this step
        /// (two passes so corners work), so walls are never entered and the player slides along them.
        /// </summary>
        Vector3 SlideAlongWalls(Vector3 vPlane, Vector3 up, float dt)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                float dist = vPlane.magnitude * dt;
                if (dist < 1e-4f) return vPlane;
                Vector3 dir = vPlane / (dist / dt);
                // lift the bottom sphere a little so floors and small steps don't count as walls
                CapsulePoints(up * Mathf.Max(0.06f, stepHeight), 0.02f, out var a, out var b, out float r);
                int n = Physics.CapsuleCastNonAlloc(a, b, r, dir, sweepHits, dist + 0.06f, groundMask, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue; Vector3 normal = Vector3.zero;
                for (int i = 0; i < n; i++)
                {
                    var h = sweepHits[i];
                    if (h.collider == col || h.collider.attachedRigidbody == rb || h.distance <= 0f) continue;
                    if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue; // pushables
                    if (Vector3.Dot(h.normal, up) > 0.6f) continue; // walkable slope
                    if (h.distance < best) { best = h.distance; normal = h.normal; }
                }
                if (best == float.MaxValue) return vPlane;
                Vector3 wallN = Vector3.ProjectOnPlane(normal, up).normalized;
                float into = Vector3.Dot(vPlane, wallN);
                if (into >= 0f) return vPlane;
                // keep what takes us up to the wall, drop the rest of the push into it
                float maxInto = Mathf.Max(0f, best - 0.02f) * Mathf.Max(0f, Vector3.Dot(dir, -wallN)) / dt;
                Vector3 along = vPlane - wallN * into;
                vPlane = along - wallN * Mathf.Min(-into, maxInto);
            }
            return vPlane;
        }

        /// <summary>Walking into a ledge no higher than <see cref="stepHeight"/> lifts the player onto it.</summary>
        void TryStepUp(Vector3 vPlane, Vector3 up, float dt)
        {
            if (vPlane.sqrMagnitude < 0.25f) return;
            Vector3 dir = vPlane.normalized;
            float reach = col.radius + 0.12f;
            Vector3 feet = transform.TransformPoint(col.center) - up * (col.height * 0.5f - 0.03f);
            // something blocks the shins...
            if (!Physics.Raycast(feet + up * 0.05f, dir, out var low, reach, groundMask, QueryTriggerInteraction.Ignore)) return;
            if (Vector3.Dot(low.normal, up) > 0.6f || low.collider.attachedRigidbody == rb) return;
            // ...but nothing at step height, and there is a floor on top of it
            if (Physics.Raycast(feet + up * (stepHeight + 0.05f), dir, reach + 0.1f, groundMask, QueryTriggerInteraction.Ignore)) return;
            Vector3 top = feet + up * (stepHeight + 0.05f) + dir * (reach + 0.05f);
            if (!Physics.Raycast(top, -up, out var floor, stepHeight + 0.05f, groundMask, QueryTriggerInteraction.Ignore)) return;
            if (Vector3.Dot(floor.normal, up) < 0.6f) return;
            float rise = Vector3.Dot(floor.point - feet, up);
            if (rise <= 0.02f || rise > stepHeight) return;
            // room for the whole capsule up there?
            CapsulePoints(up * (rise + 0.02f) + dir * 0.1f, 0.03f, out var a, out var b, out float r);
            int blocked = Physics.OverlapCapsuleNonAlloc(a, b, r, overlap, groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < blocked; i++)
                if (overlap[i] != col && overlap[i].attachedRigidbody != rb) return;
            rb.position += up * (rise + 0.02f);
        }

        Vector3 ComputeCarry()
        {
            Vector3 carry = Vector3.zero;
            Transform t = IsGrounded && GroundCollider != null ? GroundCollider.transform : null;
            if (t != null && t == carryTransform)
            {
                Vector3 now = t.TransformPoint(carryLocalPoint);
                carry = (now - carryWorldPoint) / Time.fixedDeltaTime;
                if (carry.sqrMagnitude > 400f) carry = Vector3.zero; // teleports / resets
            }
            carryTransform = t;
            if (t != null)
            {
                carryWorldPoint = rb.position;
                carryLocalPoint = t.InverseTransformPoint(carryWorldPoint);
            }
            return carry;
        }

        void CheckGround(Vector3 up)
        {
            float radius = col.radius * 0.9f;
            float dist = col.height * 0.5f - radius + groundCheckDistance;
            Vector3 origin = transform.TransformPoint(col.center);
            int n = Physics.SphereCastNonAlloc(origin, radius, -up, hits, dist, groundMask, QueryTriggerInteraction.Ignore);
            IsGrounded = false;
            GroundCollider = null;
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var hit = hits[i];
                if (hit.collider == col || hit.distance <= 0f || Vector3.Dot(hit.normal, up) < 0.5f) continue;
                if (hit.collider.attachedRigidbody == rb) continue;
                if (hit.distance < best)
                {
                    best = hit.distance;
                    IsGrounded = true;
                    GroundCollider = hit.collider;
                }
            }
        }

        void OnCollisionStay(Collision c)
        {
            if (!IsGrounded || MoveDirection.sqrMagnitude < 0.1f) return;
            var pushable = c.collider.GetComponentInParent<Pushable>();
            if (pushable == null || pushable.gameObject == gameObject) return;
            // direction from us to the contact point (independent of which way the contact normal is reported)
            Vector3 toContact = Vector3.ProjectOnPlane(c.GetContact(0).point - transform.position, Up);
            if (toContact.sqrMagnitude < 0.0025f) return;
            if (Vector3.Dot(MoveDirection.normalized, toContact.normalized) > 0.5f)
            {
                pushable.AddPush(MoveDirection.normalized, this);
                lastPushTime = Time.time;
            }
        }

        /// <summary>Shove the player (e.g. a swinging cable). Control is reduced briefly.</summary>
        public void Knockback(Vector3 velocity, float stun = 0.45f)
        {
            if (!CanBeHurt) return;
            rb.linearVelocity = velocity;
            stunnedUntil = Time.time + stun;
            Sfx.Play(SfxId.Hit, 0.7f);
        }

        public void Respawn()
        {
            if (Time.time - LastRespawnTime < 0.2f) return;
            Vector3 p = Checkpoint.GetSpawnPoint(playerIndex, spawnPosition);
            rb.linearVelocity = Vector3.zero;
            rb.position = p;
            transform.position = p;
            rb.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Facing = Vector3.right;
            jumpBuffer = 0f;
            stunnedUntil = 0f;
            carryTransform = null;
            invulnerableUntil = Time.time + respawnGrace;
            LastRespawnTime = Time.time;
            Sfx.Play(SfxId.Respawn, 0.6f);
            Respawned?.Invoke(this);
        }

        /// <summary>Called by hazards. Ignored during the short grace period after respawning.</summary>
        public void Kill()
        {
            if (!CanBeHurt) return;
            Respawn();
        }

        public void TeleportTo(Vector3 p)
        {
            rb.linearVelocity = Vector3.zero;
            rb.position = p;
            transform.position = p;
            carryTransform = null;
        }
    }
}
