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

        public float Yaw => yaw;
        public float Pitch => pitch;

        /// <summary>Weapons kick the view up a little.</summary>
        public void AddRecoil(float degrees) => recoilPitch += degrees;

        void Start()
        {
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
            bool playing = Playing && !StageManagerMissionShowing();
            bool touch = Application.isMobilePlatform || Touchscreen.current != null && Mouse.current == null;

            // cursor: locked while playing on a computer, free in menus / pause
            if (!Application.isMobilePlatform)
            {
                var want = playing ? CursorLockMode.Locked : CursorLockMode.None;
                if (Cursor.lockState != want) { Cursor.lockState = want; Cursor.visible = !playing; }
            }

            Vector2 drag = VirtualInput.ConsumeLook(player != null ? player.playerIndex : 0); // phone drag-to-look (degrees)
            if (!playing) return;
            if (touch) { yaw += drag.x; pitch -= drag.y; }
            else if (Mouse.current != null)
            {
                Vector2 d = Mouse.current.delta.ReadValue() * mouseSensitivity * ControlSettings.LookSensitivity;
                yaw += d.x;
                pitch -= d.y;
            }
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        static bool StageManagerMissionShowing() => StageManager.Instance != null && StageManager.Instance.MissionShowing;

        void LateUpdate()
        {
            if (player == null) return;
            smoothUp = Vector3.Slerp(smoothUp, player.Up, Time.deltaTime * 8f);
            recoilPitch = Mathf.MoveTowards(recoilPitch, 0f, Time.deltaTime * 18f);
            Quaternion upRot = Quaternion.FromToRotation(Vector3.up, smoothUp);
            transform.SetPositionAndRotation(
                player.transform.position + smoothUp * eyeHeight,
                upRot * Quaternion.Euler(Mathf.Clamp(pitch - recoilPitch, minPitch, maxPitch), yaw, 0f));
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
