using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// The AUG "Gravity Blaster": a first-person laser rifle held in front of the camera.
    /// Fire: hold Left Mouse or F (phone: FIRE button). Reload: R (tap) — also reloads by itself when empty.
    /// Shots are instant lasers from the screen centre: a glowing beam from the muzzle, a muzzle flash, a spark at
    /// the hit point and damage to any <see cref="Ch2Enemy"/>. Limited ammo per the GDD: magazine + reserve,
    /// refilled by ammo pickups (see <see cref="AddAmmo"/>).
    /// </summary>
    public class Ch2LaserGun : MonoBehaviour
    {
        [Header("Parts")]
        public Transform model;          // the AUG mesh (child of this viewmodel)
        public Transform muzzle;         // where the laser leaves the barrel
        public Camera view;

        [Header("Shooting")]
        public float shotsPerSecond = 7f;
        public float damage = 25f;
        public float range = 150f;
        public int magazineSize = 35;
        public int reserveAmmo = 150;
        public float reloadTime = 1.4f;
        public LayerMask hitMask = ~0;

        [Header("Laser look")]
        public Color laserColor = new Color(0.25f, 0.95f, 1f);
        public float beamWidth = 0.035f;
        public float beamTime = 0.06f;

        [Header("Feel")]
        public Vector3 hipPosition = new Vector3(0.17f, -0.17f, 0.38f);
        public float recoilKick = 0.05f;
        public float viewRecoil = 0.8f;

        public int Ammo { get; private set; }
        public int Reserve => reserveAmmo;
        public bool Reloading => reloadEnd > 0f;

        float nextShot, reloadEnd, bobPhase, rechargeEnd;
        const float EmergencyDelay = 3f;
        bool firing;
        Ch2Enemy target, feedbackTarget;
        string feedback;
        float feedbackUntil;
        int reloadStep;
        PlayerController player;
        Ch2FirstPersonCamera fpCam;
        bool touchFire;
        Light torch;
        Transform torchLens;
        public bool TorchOn => torch != null && torch.enabled;

        void Start()
        {
            Ammo = magazineSize;
            hitMask &= ~(1 << 2); // flying robot debris never eats shots
            if (GetComponent<Ch2Arms>() == null) gameObject.AddComponent<Ch2Arms>();
            transform.localPosition = hipPosition;
            BuildRedDot();
            if (view == null) view = GetComponentInParent<Camera>();
            fpCam = GetComponentInParent<Ch2FirstPersonCamera>();
            player = fpCam != null ? fpCam.player : FindAnyObjectByType<PlayerController>();
            // the gun never casts shadows or collides
            foreach (var r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var c in GetComponentsInChildren<Collider>()) Destroy(c);
            BuildTorch();
        }

        /// <summary>Small torch under the barrel (Q). Soft, a little below medium, with real shadows.</summary>
        void BuildTorch()
        {
            var cam = view != null ? view.transform : transform.parent;
            var go = new GameObject("Gun torch");
            go.transform.SetParent(cam, false);
            go.transform.localPosition = new Vector3(0.1f, -0.1f, 0.8f); // ahead of the muzzle so it lights the room, not the gun
            torch = go.AddComponent<Light>();
            torch.type = LightType.Spot;
            torch.color = new Color(1f, 0.94f, 0.82f);
            torch.intensity = 5.5f;
            torch.range = 20f;
            torch.spotAngle = 52f;
            torch.innerSpotAngle = 24f;
            torch.shadows = LightShadows.Soft;
            torch.shadowStrength = 0.75f;
            torch.enabled = false;
            // the lamp on the gun: a little housing with a lens that glows while the torch is on
            var housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(housing.GetComponent<Collider>());
            housing.name = "Torch housing";
            housing.transform.SetParent(transform, false);
            housing.transform.localPosition = new Vector3(0.036f, 0.006f, 0.255f);
            housing.transform.localScale = new Vector3(0.03f, 0.03f, 0.07f);
            var hm = new Material(Shader.Find("Universal Render Pipeline/Lit")) { hideFlags = HideFlags.HideAndDontSave };
            hm.SetColor("_BaseColor", new Color(0.08f, 0.09f, 0.1f));
            hm.SetFloat("_Metallic", 0.7f);
            hm.SetFloat("_Smoothness", 0.6f);
            var hr = housing.GetComponent<MeshRenderer>();
            hr.sharedMaterial = hm;
            hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            housing.layer = gameObject.layer;
            var lens = new GameObject("Torch lens").transform;
            lens.SetParent(transform, false);
            lens.localPosition = new Vector3(0.036f, 0.006f, 0.292f);
            Ch2Fx.GlowQuad(lens, new Color(1f, 0.92f, 0.75f), 3f, 0.05f);
            torchLens = lens;
            lens.gameObject.SetActive(false);
        }

        void ToggleTorch()
        {
            if (torch == null) return;
            torch.enabled = !torch.enabled;
            torchLens.gameObject.SetActive(torch.enabled);
            Ch2Audio.Play(Ch2Sound.Empty, 0.5f);
        }

        static bool Playing => Ch2Station.Instance != null ? Ch2Station.Instance.CombatActive
            : StageManager.Instance == null || (StageManager.Instance.State == StageState.Playing && !StageManager.Instance.MissionShowing);

        void Update()
        {
            float t = Time.time;
            if (Playing && Reloading && t >= reloadEnd) FinishReload();

            if (Playing)
            {
                var kb = Keyboard.current; var mouse = Mouse.current;
                ReadTouch();
                bool fire = touchFire || (mouse != null && mouse.leftButton.isPressed) || (kb != null && kb.fKey.isPressed);
                bool pressed = fire && !firing;
                firing = fire;
                if (kb != null && kb.rKey.wasPressedThisFrame) StartReload();
                if (kb != null && kb.qKey.wasPressedThisFrame) ToggleTorch();
                if (torchLens != null && torchLens.gameObject.activeSelf && view != null)
                    torchLens.rotation = Quaternion.LookRotation(torchLens.position - view.transform.position);

                if (Ammo == 0 && reserveAmmo == 0)
                {
                    if (pressed) Ch2Audio.Play(Ch2Sound.Empty, 0.5f);
                    if (rechargeEnd == 0f) rechargeEnd = t + EmergencyDelay;
                    if (t >= rechargeEnd)
                    {
                        Ammo = Mathf.Min(6, magazineSize);
                        rechargeEnd = 0f;
                        Ch2Audio.Play(Ch2Sound.Bolt, 0.6f);
                    }
                }
                else rechargeEnd = 0f;

                if (Ammo == 0 && reserveAmmo > 0) StartReload();
                if (fire && Ammo > 0 && !Reloading && t >= nextShot)
                {
                    Shoot();
                    float interval = 1f / Mathf.Max(1f, shotsPerSecond);
                    // Preserve cadence across frame boundaries without banking shots during a pause.
                    float late = pressed ? 0f : Mathf.Min(t - nextShot, Mathf.Min(Time.deltaTime, interval * 0.5f));
                    nextShot = t + interval - late;
                }
                target = Physics.Raycast(view.transform.position, view.transform.forward, out var focus,
                    range, hitMask, QueryTriggerInteraction.Ignore) ? focus.collider.GetComponentInParent<Ch2Enemy>() : null;
            }
            else
            {
                firing = touchFire = touchAim = false;
                target = null;
            }

            bool aiming = Playing && !Reloading && ((Mouse.current != null && Mouse.current.rightButton.isPressed) || touchAim);
            Aim = Mathf.MoveTowards(Aim, aiming ? 1f : 0f, Time.deltaTime * 6f);

            UpdateImpacts();
            heat = Mathf.MoveTowards(heat, 0f, Time.deltaTime * (Time.time < nextShot + 0.1f ? 0.4f : 2.2f));
            hitMarker = Mathf.MoveTowards(hitMarker, 0f, Time.deltaTime * 5f);
            Animate();
        }

        void Shoot()
        {
            Ammo--;
            Vector3 origin = view.transform.position;
            // sustained fire opens the spread a little; the first shot is dead on
            float spread = Mathf.Lerp(0f, 0.9f, heat) * (1f - Aim * 0.85f) * Mathf.Deg2Rad;
            Vector3 dir = (view.transform.forward
                           + view.transform.right * Random.Range(-spread, spread)
                           + view.transform.up * Random.Range(-spread, spread)).normalized;
            Vector3 end = origin + dir * range;
            Vector3 from = muzzle != null ? muzzle.position : origin;
            if (Physics.Raycast(origin, dir, out var hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var enemy = hit.collider.GetComponentInParent<Ch2Enemy>();
                bool damaged = false;
                if (enemy != null)
                {
                    bool interrupt = enemy.CanInterrupt;
                    bool charged = enemy.Charging;
                    damaged = enemy.HitByBlaster(damage, hit.point);
                    hitMarker = damaged ? 1f : 0f;
                    hitKill = damaged && enemy.Dead;
                    feedback = !damaged ? "SHIELDED" : hitKill ? "DESTROYED" : interrupt ? "INTERRUPTED" : charged ? "OVERLOAD" : null;
                    feedbackTarget = enemy;
                    feedbackUntil = Time.time + 0.45f;
                }
                bool handled = enemy == null && Ch2Destruction.Hit(hit, dir);
                // the hit lands when the bolt gets there, so the spark and sound match what you see
                float delay = Vector3.Distance(from, end) / BoltSpeed;
                if (!handled) pendingImpacts.Add((Time.time + delay, hit.point, hit.normal, enemy != null, damaged));
            }
            Ch2Fx.Bolt(from, end, laserColor, BoltSpeed, 2.4f, beamWidth);
            if (muzzle != null) Ch2Fx.MuzzleFlash(muzzle, muzzle.forward, laserColor, 0.05f, true);
            Ch2Audio.Play(Ch2Sound.RifleShot, 0.55f);
            // recoil: a spring impulse on the viewmodel and a kick of the view, a little random each shot
            recoilVel += new Vector3(Random.Range(-0.6f, 0.6f), 0.35f, -recoilKick * 38f);
            recoilRotVel += new Vector3(-18f * (1f + heat), Random.Range(-7f, 7f), Random.Range(-9f, 9f));
            heat = Mathf.Min(1f, heat + 0.12f);
            if (fpCam != null) fpCam.AddRecoil(viewRecoil * (1f + heat * 0.6f) * (1f - 0.45f * Aim), Random.Range(-0.2f, 0.2f));
        }

        const float BoltSpeed = 190f;
        readonly List<(float at, Vector3 point, Vector3 normal, bool enemy, bool damaged)> pendingImpacts = new();
        float heat, hitMarker;
        bool hitKill;
        Vector3 recoilPos, recoilVel, recoilRot, recoilRotVel, swayRot, lastLook;
        float landDip, landVel, stepTimer;
        bool wasGrounded = true;
        float airVel;

        void UpdateImpacts()
        {
            for (int i = pendingImpacts.Count - 1; i >= 0; i--)
            {
                var p = pendingImpacts[i];
                if (Time.time < p.at) continue;
                pendingImpacts.RemoveAt(i);
                Ch2Fx.Impact(p.point, p.normal, p.damaged ? new Color(1f, 0.55f, 0.2f) : laserColor, p.enemy, p.damaged ? 1.25f : 1f);
                Ch2Audio.PlayAt(p.enemy ? Ch2Sound.ImpactBot : Ch2Sound.ImpactWall, p.point, p.enemy ? 0.7f : 0.45f, 30f);
            }
        }

        public void StartReload()
        {
            if (Reloading || Ammo >= magazineSize || reserveAmmo <= 0) return;
            reloadEnd = Time.time + reloadTime;
            reloadStep = 0;
        }

        void FinishReload()
        {
            reloadEnd = 0f;
            int need = magazineSize - Ammo;
            int take = Mathf.Min(need, reserveAmmo);
            Ammo += take;
            reserveAmmo -= take;
        }

        /// <summary>Ammo pickup.</summary>
        public void AddAmmo(int amount) => reserveAmmo += Mathf.Max(0, amount);

        public void EnsureAmmo(int minimumTotal) => reserveAmmo = Mathf.Max(reserveAmmo, minimumTotal - Ammo);

        // ---------- viewmodel motion: weight, sway, walk bob, landing, recoil spring, reload ----------
        static Vector3 Spring(ref Vector3 x, ref Vector3 v, float stiffness, float damping, float dt)
        {
            v += (-x * stiffness - v * damping) * dt;
            x += v * dt;
            return x;
        }

        void Animate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;


            Vector3 planar = Vector3.zero;
            bool grounded = true;
            float vertical = 0f;
            if (player != null)
            {
                var rb = player.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    planar = Vector3.ProjectOnPlane(rb.linearVelocity, player.Up);
                    vertical = Vector3.Dot(rb.linearVelocity, player.Up);
                }
                grounded = player.IsGrounded;
            }
            float speed01 = Mathf.Clamp01(planar.magnitude / 6f) * (grounded ? 1f : 0.15f);

            // walk cycle: ~1.9 steps a second at full speed; gun dips on each footfall and rolls side to side
            float stepRate = Mathf.Lerp(1.2f, 1.95f, speed01);
            bobPhase += dt * stepRate * Mathf.PI * (speed01 > 0.05f ? 1f : 0.35f);
            float breathe = Mathf.Sin(Time.time * 1.6f) * 0.0025f;
            float footfall = Mathf.Abs(Mathf.Sin(bobPhase));
            Vector3 bob = new Vector3(Mathf.Cos(bobPhase) * 0.016f, -footfall * 0.019f + 0.009f, 0f) * speed01;
            Vector3 bobRot = new Vector3(footfall * 1.6f, Mathf.Cos(bobPhase) * 1.2f, Mathf.Cos(bobPhase) * -2.2f) * speed01;

            // footsteps on each dip
            if (grounded && speed01 > 0.25f)
            {
                stepTimer -= dt * stepRate * 2f;
                if (stepTimer <= 0f) { stepTimer += 1f; Ch2Audio.Play(Ch2Sound.Step, 0.35f + speed01 * 0.2f); }
            }
            else stepTimer = 0.25f;

            // landing: a heavy dip that springs back
            if (!grounded) airVel = vertical;
            if (grounded && !wasGrounded && airVel < -3f)
            {
                landVel -= Mathf.Clamp(-airVel * 0.05f, 0.08f, 0.45f);
                Ch2Audio.Play(Ch2Sound.Land, Mathf.Clamp01(-airVel / 12f) * 0.8f + 0.2f);
                if (fpCam != null) fpCam.AddLand(Mathf.Clamp(-airVel * 0.012f, 0.02f, 0.12f));
            }
            wasGrounded = grounded;
            landVel += (-landDip * 180f - landVel * 16f) * dt;
            landDip += landVel * dt;
            Vector3 air = grounded ? Vector3.zero : new Vector3(0f, Mathf.Clamp(-vertical * 0.004f, -0.02f, 0.03f), 0f);

            // sway: the gun lags behind the view when you turn, like it has mass
            Vector3 look = fpCam != null ? new Vector3(fpCam.Pitch, fpCam.Yaw, 0f) : Vector3.zero;
            Vector3 lookDelta = new Vector3(Mathf.DeltaAngle(lastLook.x, look.x), Mathf.DeltaAngle(lastLook.y, look.y), 0f);
            lastLook = look;
            Vector3 swayTarget = new Vector3(lookDelta.x * 0.9f, -lookDelta.y * 0.9f, -lookDelta.y * 1.4f) / Mathf.Max(dt * 60f, 0.5f);
            swayTarget = Vector3.ClampMagnitude(swayTarget, 7f);
            swayRot = Vector3.Lerp(swayRot, swayTarget, 1f - Mathf.Exp(-9f * dt));

            // recoil springs (position kicks back, muzzle climbs, then settles)
            Spring(ref recoilPos, ref recoilVel, 260f, 22f, dt);
            Spring(ref recoilRot, ref recoilRotVel, 240f, 20f, dt);

            // reload: tilt the gun, pull the mag (sound), seat it (sound), rack the bolt (sound), bring it back
            Vector3 reloadPos = Vector3.zero, reloadRot = Vector3.zero;
            if (Reloading)
            {
                float k = 1f - (reloadEnd - Time.time) / reloadTime;
                float inOut = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / 0.18f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - k) / 0.18f));
                reloadPos = new Vector3(-0.04f, -0.07f, -0.02f) * inOut;
                reloadRot = new Vector3(14f, -12f, 28f) * inOut;
                if (reloadStep == 0 && k > 0.22f) { reloadStep = 1; Ch2Audio.Play(Ch2Sound.MagOut, 0.7f); }
                if (reloadStep == 1 && k > 0.58f) { reloadStep = 2; Ch2Audio.Play(Ch2Sound.MagIn, 0.8f); recoilVel += new Vector3(0f, 0.25f, 0f); recoilRotVel += new Vector3(-30f, 0f, 0f); }
                if (reloadStep == 2 && k > 0.8f) { reloadStep = 3; Ch2Audio.Play(Ch2Sound.Bolt, 0.75f); recoilVel += new Vector3(0f, 0f, -0.5f); }
                // magazine slides out of view during the swap
                if (k > 0.25f && k < 0.6f) reloadPos += new Vector3(0f, -0.03f, 0f) * Mathf.Sin((k - 0.25f) / 0.35f * Mathf.PI);
            }

            // aiming: the gun comes up to the eye so you look straight through the red dot sight
            float aimK = Mathf.SmoothStep(0f, 1f, Aim), steady = 1f - aimK * 0.85f;
            Vector3 pos = Vector3.Lerp(hipPosition, AimPosition, aimK) + bob * steady + air + Vector3.up * (breathe + landDip) + recoilPos * 0.01f + reloadPos
                          + new Vector3(-swayRot.y * 0.0012f, swayRot.x * 0.0012f, 0f);
            transform.localPosition = pos;
            transform.localRotation = Quaternion.Euler((bobRot + swayRot) * steady + recoilRot * 0.1f * Mathf.Lerp(1f, 0.5f, aimK) + reloadRot + new Vector3(landDip * -40f, 0f, 0f));
        }

        // ---------- red dot sight on the top rail (between the AUG's iron sights, raised above them) ----------
        static readonly Vector3 SightLens = new Vector3(0f, 0.146f, 0.02f);   // lens centre in the viewmodel's space
        Vector3 AimPosition => new Vector3(-SightLens.x, -SightLens.y, 0.21f - SightLens.z);

        void BuildRedDot()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (lit == null || unlit == null) return;
            var body = new Material(lit) { name = "Red dot body", hideFlags = HideFlags.HideAndDontSave };
            body.SetColor("_BaseColor", new Color(0.09f, 0.1f, 0.11f));
            body.SetFloat("_Metallic", 0.6f);
            body.SetFloat("_Smoothness", 0.55f);
            var dotMat = new Material(unlit) { name = "Red dot", hideFlags = HideFlags.HideAndDontSave };
            dotMat.SetColor("_BaseColor", new Color(4f, 0.25f, 0.15f));
            var root = new GameObject("Red dot sight").transform;
            root.SetParent(transform, false);
            void Box(string n, Vector3 centre, Vector3 size, Material m)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = n;
                Destroy(b.GetComponent<Collider>());
                b.transform.SetParent(root, false);
                b.transform.localPosition = centre;
                b.transform.localScale = size;
                var r = b.GetComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Vector3 L = SightLens;
            const float half = 0.019f, bar = 0.0045f, depth = 0.016f;
            Box("Mount", new Vector3(0f, 0.104f, L.z), new Vector3(0.026f, 0.038f, 0.04f), body);             // riser on the rail
            Box("Frame bottom", L + Vector3.down * half, new Vector3(half * 2f + bar, bar, depth), body);
            Box("Frame top", L + Vector3.up * half, new Vector3(half * 2f + bar, bar, depth), body);
            Box("Frame left", L + Vector3.left * half, new Vector3(bar, half * 2f, depth), body);
            Box("Frame right", L + Vector3.right * half, new Vector3(bar, half * 2f, depth), body);
            Box("Hood", L + new Vector3(0f, half + 0.003f, 0.006f), new Vector3(half * 2f + bar, 0.003f, depth + 0.012f), body);
            // the dot itself, in the middle of the window
            var dot = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dot.name = "Dot";
            Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(root, false);
            dot.transform.localPosition = L + Vector3.forward * 0.004f;
            dot.transform.localScale = Vector3.one * 0.0022f;
            var dr = dot.GetComponent<MeshRenderer>();
            dr.sharedMaterial = dotMat;
            dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>0 = hip, 1 = fully aimed (hold right mouse, or AIM on phones).</summary>
        public static float Aim { get; private set; }
        bool touchAim;

        // ---------- HUD: crosshair, ammo, phone FIRE / RELOAD buttons ----------
        void OnGUI()
        {
            if (!Playing) return;
            float s = Screen.height / 720f;
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var old = GUI.color;
            GUI.color = new Color(laserColor.r, laserColor.g, laserColor.b, laserColor.a * (1f - Aim));
            float g = (4f + heat * 9f) * s, len = 9f * s, th = Mathf.Max(1f, 2f * s);
            GUI.DrawTexture(new Rect(c.x - g - len, c.y - th / 2, len, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x + g, c.y - th / 2, len, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - th / 2, c.y - g - len, th, len), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - th / 2, c.y + g, th, len), Texture2D.whiteTexture);
            if (hitMarker > 0f)
            {
                // diagonal hit marker, red on a kill
                GUI.color = hitKill ? new Color(1f, 0.35f, 0.25f, hitMarker) : new Color(1f, 1f, 1f, hitMarker);
                var m = GUI.matrix;
                float d = 7f * s, ml = 8f * s;
                for (int i = 0; i < 4; i++)
                {
                    GUIUtility.RotateAroundPivot(45f + i * 90f, c);
                    GUI.DrawTexture(new Rect(c.x + d, c.y - th / 2, ml, th), Texture2D.whiteTexture);
                    GUI.matrix = m;
                }
            }
            GUI.color = old;
            DrawAmmoCard();
            GUI.matrix = Matrix4x4.identity;

            if (TouchControls)
            {
                UIKit.Begin();
                DrawTouchButton(FireRect, "FIRE", touchFire);
                DrawTouchButton(AimRect, touchAim ? "HIP" : "AIM", touchAim);
                DrawTouchButton(ReloadRect, "R", Reloading);
                DrawTouchButton(ShieldRect, "SHIELD", false);
                DrawTouchButton(LightRect, "LIGHT", TorchOn);
            }
        }

        static bool TouchControls => ControlWords.Touch || Touchscreen.current != null && Mouse.current == null;
        static float Right => Screen.width * UIKit.ReferenceHeight / Screen.height - 18f;
        static Rect FireRect => new Rect(Right - 186f, 406f, 106f, 106f);
        static Rect AimRect => new Rect(Right - 68f, 366f, 68f, 68f);
        static Rect ReloadRect => new Rect(Right - 68f, 446f, 68f, 68f);
        static Rect ShieldRect => new Rect(Right - 186f, 526f, 106f, 58f);
        static Rect LightRect => new Rect(Right - 68f, 526f, 68f, 58f);

        static void DrawTouchButton(Rect rect, string label, bool active)
        {
            MenuStyle.Tile(rect, 1, primary: active, lit: active);
            MenuStyle.Text(rect, label, UIKit.Face.Heavy, 15, MenuStyle.Ink);
        }

        void ReadTouch()
        {
            touchFire = false;
            if (!TouchControls || Touchscreen.current == null) return;
            foreach (var finger in Touchscreen.current.touches)
            {
                if (!finger.press.isPressed) continue;
                var p = finger.position.ReadValue();
                p.y = Screen.height - p.y;
                p *= UIKit.ReferenceHeight / Screen.height;
                if (FireRect.Contains(p)) touchFire = true;
                if (!finger.press.wasPressedThisFrame) continue;
                if (ReloadRect.Contains(p)) StartReload();
                else if (AimRect.Contains(p)) touchAim = !touchAim;
                else if (ShieldRect.Contains(p)) Ch2Station.Instance?.ToggleShield();
                else if (LightRect.Contains(p)) ToggleTorch();
            }
        }

        void DrawTarget(float w, float h)
        {
            var label = new Rect(w * 0.5f - 100f, h * 0.5f - 86f, 200f, 22f);
            bool recent = feedback != null && Time.time < feedbackUntil;
            if (target == null || target.Dead)
            {
                if (recent) MenuStyle.Text(label, feedback, UIKit.Face.Heavy, 14, MenuStyle.Focus);
                return;
            }
            string state = target.Protected ? "SHIELDED" : target.CanInterrupt ? "INTERRUPT" : target.Charging ? "CHARGING" : target.CombatName;
            var tint = target.Charging ? new Color(1f, 0.63f, 0.26f) : MenuStyle.Focus;
            MenuStyle.Glass(new Rect(label.center.x - 80f, label.y - 3f, 160f, 34f));
            MenuStyle.Text(label, recent && target == feedbackTarget ? feedback : state, UIKit.Face.Heavy, 13, tint, 0.06f);
            var bar = new Rect(label.center.x - 65f, label.yMax, 130f, 4f);
            UIKit.Fill(bar, UIKit.Void);
            bar.width *= Mathf.Clamp01(target.Health / target.maxHealth);
            UIKit.Fill(bar, tint);
        }

        /// <summary>Ammo card (bottom-right) and the low / empty warnings, in the HUD's glass-and-tile style.</summary>
        void DrawAmmoCard()
        {
            UIKit.Begin();
            float w = UIKit.Width, h = UIKit.Height;
            DrawTarget(w, h);
            var card = new Rect(w - (TouchControls ? 388f : 214f), h - 150f, 190f, 72f);
            MenuStyle.Glass(card);
            bool low = Ammo <= 10;
            MenuStyle.Text(new Rect(card.x + 16f, card.y + 9f, 160f, 14f), "GRAVITY BLASTER", UIKit.Face.Heavy, 11, MenuStyle.Kicker, 0.1f, TextAnchor.MiddleLeft);
            var ammoCol = Ammo == 0 ? new Color(1f, 0.42f, 0.32f) : low ? new Color(1f, 0.72f, 0.36f) : MenuStyle.Ink;
            MenuStyle.Text(new Rect(card.x + 16f, card.y + 24f, 90f, 38f), Reloading ? "··" : Ammo.ToString(), UIKit.Face.Display, 34, ammoCol, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(card.x + 84f, card.y + 32f, 90f, 26f), "/ " + reserveAmmo, UIKit.Face.Heavy, 16, MenuStyle.Muted, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Progress(new Rect(card.x + 16f, card.yMax - 11f, card.width - 32f, 4f), Reloading ? 1f - (reloadEnd - Time.time) / reloadTime : Ammo / (float)magazineSize);
            // torch hint under the card
            string hint = ControlWords.Touch ? "" : (TorchOn ? "Q · TORCH ON" : "Q · TORCH");
            if (hint != "") MenuStyle.Text(new Rect(card.x, card.yMax + 4f, card.width, 16f), hint, UIKit.Face.Heavy, 11, TorchOn ? MenuStyle.Focus : MenuStyle.Muted, 0.08f, TextAnchor.MiddleRight);

            // warning tile just under the crosshair
            string warn = null;
            bool urgent = false;
            if (Reloading) warn = "RELOADING";
            else if (Ammo == 0 && reserveAmmo == 0)
            {
                float seconds = rechargeEnd > 0f ? Mathf.Max(0f, rechargeEnd - Time.time) : EmergencyDelay;
                warn = $"BACKUP CHARGE · {seconds:0.0}s";
            }
            else if (Ammo == 0) { warn = ControlWords.Touch ? "OUT OF AMMO · TAP R" : "OUT OF AMMO · PRESS R TO RELOAD"; urgent = true; }
            else if (low && reserveAmmo > 0) warn = ControlWords.Touch ? "LOW AMMO · TAP R" : "LOW AMMO · PRESS R TO RELOAD";
            else if (low) warn = "LOW AMMO · FIND AMMO CELLS";
            if (warn == null) return;
            float tw = Mathf.Max(220f, MenuStyle.Measure(warn, UIKit.Face.Heavy, 13, 0.08f) + 40f);
            var r = new Rect((w - tw) * 0.5f, h * 0.5f + 46f, tw, 32f);
            bool blink = !urgent || Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.38f;
            if (Reloading) MenuStyle.Glass(r); else MenuStyle.Tile(r, 2, primary: urgent && blink, muted: !blink);
            MenuStyle.Text(r, warn, UIKit.Face.Heavy, 13, urgent ? MenuStyle.Ink : new Color(1f, 0.8f, 0.5f), 0.08f);
        }

        void OnDisable()
        {
            firing = touchFire = touchAim = false;
            Aim = 0f;
        }

    }
}
