using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Procedural animation for the rigged Chapter 2 astronaut (no animation clips needed).
    /// Uses the model's own bones: lowers the arms from the bind pose, swings arms and legs with walking speed,
    /// bends knees and elbows, leans the spine, bobs the hips, and tucks the legs while in the air.
    /// Bones are found by name (Hips, Spine, Left arm, Left elbow, Left leg, Left knee, ...).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class Ch2AstronautWalk : MonoBehaviour
    {
        [Header("Bones (found by name if empty)")]
        public Transform hips, spine, chest;
        public Transform leftArm, leftElbow, rightArm, rightElbow;
        public Transform leftLeg, leftKnee, rightLeg, rightKnee;

        [Header("Walk")]
        public float legSwing = 32f;
        public float armSwing = 28f;
        public float kneeBend = 45f;
        public float elbowBend = 25f;
        public float cadence = 9f;
        public float speedForFullSwing = 5f;
        public float spineLean = 8f;
        public float hipBob = 0.04f;

        [Header("Arms at rest")]
        [Tooltip("How far the arms come down from the bind pose (1 = straight down along the body).")]
        [Range(0f, 1f)] public float armsDown = 0.85f;
        [Tooltip("Arms angle slightly outward so they don't sink into the bulky suit.")]
        public float armsOutward = 0.25f;

        PlayerController player;
        Rigidbody body;
        Transform root;
        Vector3 lastPos;
        float phase, amount, air;
        Vector3 hipsRestPos;
        Quaternion[] rest;
        Transform[] bones;
        Vector3 leftArmDirLocal, rightArmDirLocal; // bind-pose arm direction, in the root's space

        void Awake()
        {
            player = GetComponentInParent<PlayerController>();
            body = player != null ? player.GetComponent<Rigidbody>() : null;
            root = player != null ? player.transform : transform;
            FindBones();
            bones = new[] { hips, spine, chest, leftArm, leftElbow, rightArm, rightElbow, leftLeg, leftKnee, rightLeg, rightKnee };
            rest = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) rest[i] = bones[i].localRotation;
            if (hips != null) hipsRestPos = hips.localPosition;
            leftArmDirLocal = ArmDir(leftArm, leftElbow);
            rightArmDirLocal = ArmDir(rightArm, rightElbow);
            lastPos = root.position;
        }

        Vector3 ArmDir(Transform arm, Transform elbow)
        {
            if (arm == null || elbow == null) return Vector3.down;
            return root.InverseTransformDirection((elbow.position - arm.position).normalized);
        }

        void FindBones()
        {
            hips = hips ? hips : Find("Hips");
            spine = spine ? spine : Find("Spine");
            chest = chest ? chest : Find("Chest");
            leftArm = leftArm ? leftArm : Find("Left arm");
            leftElbow = leftElbow ? leftElbow : Find("Left elbow");
            rightArm = rightArm ? rightArm : Find("Right arm");
            rightElbow = rightElbow ? rightElbow : Find("Right elbow");
            leftLeg = leftLeg ? leftLeg : Find("Left leg");
            leftKnee = leftKnee ? leftKnee : Find("Left knee");
            rightLeg = rightLeg ? rightLeg : Find("Right leg");
            rightKnee = rightKnee ? rightKnee : Find("Right knee");
        }

        Transform Find(string boneName)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, boneName, System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 up = player != null ? player.Up : root.up;
            Vector3 v = body != null ? body.linearVelocity : (root.position - lastPos) / dt;
            lastPos = root.position;
            if (player != null) v -= player.CarryVelocity;
            float speed = Vector3.ProjectOnPlane(v, up).magnitude;
            if (player != null && player.MoveDirection.sqrMagnitude < 0.01f) speed = Mathf.Min(speed, 0.5f);

            bool grounded = player == null || player.IsGrounded;
            amount = Mathf.MoveTowards(amount, Mathf.Clamp01(speed / speedForFullSwing), dt * 5f);
            air = Mathf.MoveTowards(air, grounded ? 0f : 1f, dt * 6f);
            phase += dt * cadence * Mathf.Lerp(0.5f, 1.1f, amount);
            float s = Mathf.Sin(phase);
            float walk = amount * (1f - air);

            // back to the bind pose every frame, then layer the motion on top (world-space rotations)
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) bones[i].localRotation = rest[i];

            Vector3 right = root.right;
            Vector3 fwd = root.forward;

            // hips bob + spine lean
            if (hips != null) hips.localPosition = hipsRestPos + hips.parent.InverseTransformVector(up) * (Mathf.Abs(s) * hipBob * walk);
            Rotate(spine, right, -spineLean * amount);

            // arms: first bring them down from the T/A pose, then swing opposite to the legs
            LowerArm(leftArm, leftArmDirLocal, -1f);
            LowerArm(rightArm, rightArmDirLocal, 1f);
            Rotate(leftArm, right, -s * armSwing * walk + air * -35f);
            Rotate(rightArm, right, s * armSwing * walk + air * -35f);
            Rotate(leftElbow, right, -(elbowBend + 10f * walk));
            Rotate(rightElbow, right, -(elbowBend + 10f * walk));

            // legs: positive angle swings a leg backward; the knee bends while that leg is behind / lifting
            float l = s * legSwing * walk, r = -s * legSwing * walk;
            Rotate(leftLeg, right, l - air * 30f);
            Rotate(rightLeg, right, r - air * 15f);
            Rotate(leftKnee, right, Mathf.Max(0f, s) * kneeBend * walk + air * 55f);
            Rotate(rightKnee, right, Mathf.Max(0f, -s) * kneeBend * walk + air * 35f);
        }

        void LowerArm(Transform arm, Vector3 bindDirLocal, float side)
        {
            if (arm == null || armsDown <= 0f) return;
            Vector3 cur = root.TransformDirection(bindDirLocal);
            Vector3 target = (-root.up + root.right * side * armsOutward).normalized;
            Vector3 want = Vector3.Slerp(cur, target, armsDown);
            arm.rotation = Quaternion.FromToRotation(cur, want) * arm.rotation;
        }

        static void Rotate(Transform t, Vector3 axis, float degrees)
        {
            if (t != null && Mathf.Abs(degrees) > 0.001f) t.rotation = Quaternion.AngleAxis(degrees, axis) * t.rotation;
        }
    }
}
