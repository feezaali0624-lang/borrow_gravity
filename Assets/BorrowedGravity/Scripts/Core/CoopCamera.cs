using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Side-on camera that follows its targets with a shared position and aim pivot.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CoopCamera : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<CoopCamera> all = new System.Collections.Generic.List<CoopCamera>();

        [Header("Targets")]
        public Transform[] targets;
        [Tooltip("Optional extra target (e.g. the engine carrier) kept in frame with a lower weight.")]
        public Transform extraTarget;

        [Header("Framing")]
        [Tooltip("Direction from the focus point to the camera. Keep it side-on (Z axis for a side level).")]
        public Vector3 offset = new Vector3(0f, 6.5f, -17f);
        public Vector3 lookOffset = new Vector3(0f, 0.8f, 0f);
        [Tooltip("Shifts the focus point, e.g. toward the goal so players see what is ahead.")]
        public Vector3 focusOffset = new Vector3(3f, 0f, 0f);
        public float extraDistancePerUnit = 0.55f;
        public float maxExtraDistance = 18f;
        public float minFocusY = -6f;
        [Min(0.05f)] public float smoothTime = 0.35f;
        [Tooltip("Seconds of horizontal movement to frame ahead of the astronaut.")]
        [Min(0f)] public float lookAheadSeconds = 0.16f;

        const float MaxLookAhead = 1.6f;

        [Header("Lens")]
        [Tooltip("On = real camera focal length (mm). Off = use Field of View below.")]
        public bool usePhysicalLens = true;
        [Tooltip("Focal length in mm. 35 = wide, 50 = natural (recommended), 85 = compressed/tele.")]
        [Range(14f, 200f)]
        public float focalLength = 50f;
        [Tooltip("Used only when usePhysicalLens is off.")]
        [Range(10f, 90f)]
        public float fieldOfView = 40f;

        Camera cam;
        Vector3 focus, focusVelocity;
        float distance, distanceVelocity, lookAhead;
        bool initialised;
        float shakeAmount, shakeUntil, shakeBlend;
        Transform followedTarget;
        Rigidbody followedBody;

        /// <summary>Always true: this game uses only the side-on camera. PlayerController reads it for movement axes.</summary>
        public bool SideFraming => true;

        /// <summary>The level's depth axis (flat), used so sideways moves stay on the lane.</summary>
        public Vector3 SideDepthAxis
        {
            get
            {
                var d = Vector3.ProjectOnPlane(-offset, Vector3.up);
                return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
            }
        }

        void Awake()
        {
            cam = GetComponent<Camera>();
            ApplyLens();
        }

        void OnValidate()
        {
            cam = GetComponent<Camera>();
            ApplyLens();
        }

        void OnEnable()
        {
            SnapNow();
            shakeAmount = shakeUntil = shakeBlend = 0f;
            all.Add(this);
        }
        void OnDisable() => all.Remove(this);

        void ApplyLens()
        {
            if (cam == null) return;
            if (usePhysicalLens)
            {
                cam.usePhysicalProperties = true;
                cam.sensorSize = new Vector2(36f, 24f); // full frame sensor
                cam.focalLength = focalLength;
            }
            else
            {
                cam.usePhysicalProperties = false;
                cam.fieldOfView = fieldOfView;
            }
        }

        public static void Shake(float amount, float duration)
        {
            NetSession.UiShake(amount, duration);
            foreach (var c in all)
            {
                c.shakeAmount = Mathf.Max(c.shakeAmount * (Time.time < c.shakeUntil ? 1f : 0f), amount);
                c.shakeUntil = Mathf.Max(c.shakeUntil, Time.time + duration);
            }
        }

        public void SnapNow() => initialised = false;

        public static void SnapAll()
        {
            foreach (var c in all) c.SnapNow();
        }

        void LateUpdate()
        {
            if (!TryGetBounds(out Bounds bounds)) return;
            float dt = Time.deltaTime;
            if (initialised && dt <= 0f) return;

            Vector3 side = Vector3.Cross(Vector3.up, SideDepthAxis);
            float desiredLead = HorizontalLookAhead(side);
            lookAhead = initialised ? Mathf.Lerp(lookAhead, desiredLead, 1f - Mathf.Exp(-8f * dt)) : desiredLead;
            Vector3 desiredFocus = bounds.center + focusOffset + side * lookAhead;
            desiredFocus.y = Mathf.Max(desiredFocus.y, minFocusY);

            float spread = Mathf.Max(bounds.size.x, bounds.size.y * 1.6f, bounds.size.z * 1.2f);
            float desiredDistance = offset.magnitude + Mathf.Min(maxExtraDistance, spread * extraDistancePerUnit);
            if (!initialised)
            {
                focus = desiredFocus;
                distance = desiredDistance;
                focusVelocity = Vector3.zero;
                distanceVelocity = 0f;
                initialised = true;
            }
            else
            {
                // Close long gaps after a checkpoint teleport without cutting the camera.
                float recovery = Mathf.InverseLerp(6f, 20f, Vector3.Distance(focus, desiredFocus));
                float followTime = Mathf.Lerp(smoothTime, Mathf.Min(smoothTime, 0.14f), recovery);
                focus = Vector3.SmoothDamp(focus, desiredFocus, ref focusVelocity, followTime, Mathf.Infinity, dt);
                distance = Mathf.SmoothDamp(distance, desiredDistance, ref distanceVelocity, smoothTime, Mathf.Infinity, dt);
            }

            Vector3 direction = offset.sqrMagnitude > 0.001f ? offset.normalized : -Vector3.forward;
            Vector3 displacement = direction * Mathf.Max(0.1f, distance);
            Vector3 position = focus + displacement;
            Vector3 aim = lookOffset - displacement;
            var rotation = aim.sqrMagnitude > 0.001f ? Quaternion.LookRotation(aim, Vector3.up) : transform.rotation;

            float amplitude = shakeAmount * Mathf.Clamp01((shakeUntil - Time.time) * 2f);
            shakeBlend = Mathf.Lerp(shakeBlend, amplitude, 1f - Mathf.Exp(-24f * dt));
            if (shakeBlend > 0.001f)
            {
                float phase = Time.time * 25f;
                rotation *= Quaternion.Euler(
                    (Mathf.PerlinNoise(phase, 0f) * 2f - 1f) * shakeBlend,
                    (Mathf.PerlinNoise(0f, phase) * 2f - 1f) * shakeBlend,
                    0f);
            }
            transform.SetPositionAndRotation(position, rotation);
        }

        float HorizontalLookAhead(Vector3 side)
        {
            if (!GameFlow.Solo || targets == null || targets.Length == 0) return 0f;
            Transform target = targets[0];
            if (followedTarget != target)
            {
                followedTarget = target;
                followedBody = target != null ? target.GetComponent<Rigidbody>() : null;
            }
            if (followedBody == null) return 0f;
            return Mathf.Clamp(Vector3.Dot(followedBody.linearVelocity, side) * lookAheadSeconds, -MaxLookAhead, MaxLookAhead);
        }

        bool TryGetBounds(out Bounds b)
        {
            b = default;
            bool any = false;
            if (targets != null)
            {
                foreach (var t in targets)
                {
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    if (!any) { b = new Bounds(t.position, Vector3.zero); any = true; }
                    else b.Encapsulate(t.position);
                }
            }
            if (any && extraTarget != null && extraTarget.gameObject.activeInHierarchy)
            {
                // keep the carrier roughly in frame without letting it dominate
                b.Encapsulate(Vector3.Lerp(b.center, extraTarget.position, 0.6f));
            }
            return any;
        }
    }
}