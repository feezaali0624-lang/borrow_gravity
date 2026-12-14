using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Chapter 2 first-person camera. Sits at the astronaut's eyes and turns with the mouse (cursor locked while
    /// playing) or with drag-to-look on phones (Chapter 1's VirtualControls). Follows the player's gravity "up",
    /// so gravity-flip zones still work. The astronaut body only casts a shadow (you don't see it from inside).
    /// Movement stays Chapter 1's PlayerController: it moves relative to this camera (W forward, A/D strafe).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class Ch2FirstPersonCamera : MonoBehaviour
    {
        public PlayerController player;
        [Tooltip("Eye height above the capsule centre (capsule centre is 0.9 m above the feet).")]
        public float eyeHeight = 0.72f;
        public float mouseSensitivity = 0.11f;
        public float minPitch = -80f, maxPitch = 80f;
        public bool hideBody = true;

        float yaw, pitch;
        Vector3 smoothUp = Vector3.up;
        float recoilPitch;
        Transform viewmodel;

        public float Yaw => yaw;
        public float Pitch => pitch;

        Camera cam;
        Transform viewRoot;
        Vector3 viewScale;
        float hipFov;
        float recoilYaw, landOffset, landVel, bobPhase, shake;

        /// <summary>Weapons kick the view up (and a little sideways); it settles back by itself.</summary>
        public void AddRecoil(float degrees, float yawDegrees = 0f) { recoilPitch += degrees; recoilYaw += yawDegrees; }

        /// <summary>A heavy landing pushes the eyes down for a moment.</summary>
        public void AddLand(float metres) => landVel -= metres * 14f;

        /// <summary>Short camera shake, e.g. when hit (0..1).</summary>
        public void Shake(float amount) => shake = Mathf.Max(shake, amount);

        void Start()
        {
            var gun = GetComponentInChildren<Ch2LaserGun>(true);
            viewmodel = gun != null ? gun.model : null;
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                player.ViewCamera = GetComponent<Camera>();
                Vector3 f = player.transform.forward;
                yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                if (hideBody)
                    foreach (var r in player.GetComponentsInChildren<Renderer>(true))
                        if (r.GetComponentInParent<Ch2LaserGun>() == null) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        static bool Playing => StageManager.Instance == null || StageManager.Instance.State == StageState.Playing;

        void Update()
        {
            bool playing = Playing && !StageManagerMissionShowing() && (Ch2Station.Instance == null || Ch2Station.Instance.FirstPersonActive);
            bool touch = Application.isMobilePlatform || Touchscreen.current != null && Mouse.current == null;

            // cursor: locked while playing on a computer, free in menus / pause
            if (!Application.isMobilePlatform)
            {
                var want = playing ? CursorLockMode.Locked : CursorLockMode.None;
                if (Cursor.lockState != want) { Cursor.lockState = want; Cursor.visible = !playing; }
            }

            Vector2 drag = VirtualInput.ConsumeLook(player != null ? player.playerIndex : 0); // phone drag-to-look (degrees)
            if (!playing) return;
            float aimSlow = Mathf.Lerp(1f, 0.45f, Ch2LaserGun.Aim);   // finer aim through the sight
            drag *= aimSlow;
            if (touch) { yaw += drag.x; pitch -= drag.y; }
            else if (Mouse.current != null)
            {
                Vector2 d = Mouse.current.delta.ReadValue() * mouseSensitivity * ControlSettings.LookSensitivity * aimSlow;
                yaw += d.x;
                pitch -= d.y;
            }
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        static bool StageManagerMissionShowing() => StageManager.Instance != null && StageManager.Instance.MissionShowing;

        void LateUpdate()
        {
            if (player == null) return;
            var station = Ch2Station.Instance;
            bool cinematic = station != null && station.CinematicActive;
            if (viewmodel != null && viewmodel.gameObject.activeSelf == cinematic)
                viewmodel.gameObject.SetActive(!cinematic);
            // gloves and sleeves sit beside the gun mesh: shrink the whole viewmodel away during cutscenes
            if (viewRoot == null) { var g = GetComponentInChildren<Ch2LaserGun>(true); if (g != null) { viewRoot = g.transform; viewScale = viewRoot.localScale; } }
            if (viewRoot != null) viewRoot.localScale = cinematic ? Vector3.zero : viewScale;
            if (cinematic && station.TryGetCinematicPose(out var cameraPosition, out var cameraRotation))
            {
                transform.SetPositionAndRotation(cameraPosition, cameraRotation);
                return;
            }
            if (cam == null) { cam = GetComponent<Camera>(); hipFov = cam != null ? cam.fieldOfView : 60f; }
            if (cam != null) cam.fieldOfView = Mathf.Lerp(hipFov, hipFov * 0.45f, Mathf.SmoothStep(0f, 1f, Ch2LaserGun.Aim));
            smoothUp = Vector3.Slerp(smoothUp, player.Up, Time.deltaTime * 8f);
            float dt = Time.deltaTime;
            recoilPitch = Mathf.Lerp(recoilPitch, 0f, 1f - Mathf.Exp(-9f * dt));
            recoilYaw = Mathf.Lerp(recoilYaw, 0f, 1f - Mathf.Exp(-9f * dt));
            landVel += (-landOffset * 160f - landVel * 15f) * dt;
            landOffset += landVel * dt;
            shake = Mathf.MoveTowards(shake, 0f, dt * 2.5f);

            // subtle head bob from walking, so the world moves with your steps (the gun adds its own)
            var rb = player.GetComponent<Rigidbody>();
            float speed01 = rb != null && player.IsGrounded ? Mathf.Clamp01(Vector3.ProjectOnPlane(rb.linearVelocity, player.Up).magnitude / 6f) : 0f;
            bobPhase += dt * Mathf.Lerp(1.2f, 1.95f, speed01) * Mathf.PI;
            float bobY = -Mathf.Abs(Mathf.Sin(bobPhase)) * 0.035f * speed01;
            float bobRoll = Mathf.Cos(bobPhase) * 0.35f * speed01;
            Vector2 jitter = shake > 0f ? new Vector2(Mathf.PerlinNoise(Time.time * 30f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 30f) - 0.5f) * shake * 3f : Vector2.zero;

            Quaternion upRot = Quaternion.FromToRotation(Vector3.up, smoothUp);
            transform.SetPositionAndRotation(
                player.transform.position + smoothUp * (eyeHeight + bobY + landOffset),
                upRot * Quaternion.Euler(Mathf.Clamp(pitch - recoilPitch + jitter.y, minPitch, maxPitch), yaw + recoilYaw + jitter.x, bobRoll));
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
