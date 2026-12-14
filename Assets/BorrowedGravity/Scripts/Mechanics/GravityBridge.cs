using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// A bridge that hangs in the air while its zone has no gravity and drops into place when gravity is switched on.
    /// Kinematic (moved with MovePosition) so it always lands in exactly the same spot and carries the player.
    /// </summary>
    public class GravityBridge : MonoBehaviour, IResettable
    {
        public int section;
        public GravityZone zone;
        [Tooltip("Pose when gravity is OFF (floating).")]
        public Vector3 upPosition;
        public Vector3 upEuler;
        [Tooltip("Pose when gravity is ON (in place, walkable).")]
        public Vector3 downPosition;
        public Vector3 downEuler;
        public float fallAcceleration = 22f;
        public float riseSpeed = 2.2f;
        public float bobHeight = 0.18f;

        Rigidbody rb;
        Nullifiable freeze;
        float t = 0f;      // 0 = up, 1 = down
        float fallSpeed;
        bool landed;

        public int Section => section;
        public bool IsDown => t >= 0.999f;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            freeze = GetComponent<Nullifiable>();
            Place(true);
        }

        bool GravityOn => zone != null && zone.Mode != GravityMode.Zero;

        void FixedUpdate()
        {
            if (freeze != null && freeze.IsActive) { fallSpeed = 0f; rb.isKinematic = true; return; } // frozen with Q: hangs right where it is
            float dt = Time.fixedDeltaTime;
            float dist = Vector3.Distance(upPosition, downPosition);
            if (GravityOn)
            {
                fallSpeed += fallAcceleration * dt;
                t = Mathf.Min(1f, t + fallSpeed * dt / Mathf.Max(0.1f, dist));
                if (t >= 1f && !landed)
                {
                    landed = true;
                    fallSpeed = 0f;
                    Sfx.Play(SfxId.Impact, 0.9f, 0.8f);
                }
            }
            else
            {
                fallSpeed = 0f;
                landed = false;
                t = Mathf.Max(0f, t - riseSpeed * dt / Mathf.Max(0.1f, dist));
            }
            Place(false);
        }

        void Place(bool snap)
        {
            float k = t;
            Vector3 p = Vector3.Lerp(upPosition, downPosition, k);
            // weightless: a slow bob so it reads as floating
            p.y += (1f - k) * Mathf.Sin(Time.time * 1.6f) * bobHeight;
            Quaternion r = Quaternion.Slerp(Quaternion.Euler(upEuler), Quaternion.Euler(downEuler), k);
            if (snap || rb == null) transform.SetPositionAndRotation(p, r);
            else { rb.MovePosition(p); rb.MoveRotation(r); }
        }

        public void ResetState()
        {
            // follows the zone; the zone resets itself
        }
    }
}
