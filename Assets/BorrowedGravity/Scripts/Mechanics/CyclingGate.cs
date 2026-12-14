using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// A heavy door that keeps rising and slamming down on a loop. The player waits for it to lift, then runs under.
    /// A short alarm and flashing strip warn before it drops; anyone caught under it is shoved back out.
    /// </summary>
    public class CyclingGate : MonoBehaviour
    {
        public Transform[] parts;
        public float lift = 4.2f;
        public float openTime = 2.4f;
        public float closedTime = 1.8f;
        public float riseSpeed = 4f;
        public float dropSpeed = 9f;
        public float warnTime = 0.7f;
        public float phaseOffset;
        [Tooltip("Pushes players out from under the gate while it drops.")]
        public Hazard crusher;
        public Renderer[] warningLights;

        Vector3[] closed;
        float timer;
        bool open;
        Material[] lightMats;

        void Awake()
        {
            closed = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++) closed[i] = parts[i].localPosition;
            if (warningLights != null)
            {
                lightMats = new Material[warningLights.Length];
                for (int i = 0; i < warningLights.Length; i++)
                    if (warningLights[i] != null) { lightMats[i] = warningLights[i].material; lightMats[i].EnableKeyword("_EMISSION"); }
            }
            timer = closedTime - phaseOffset;
        }

        void Update()
        {
            timer -= Time.deltaTime;
            bool warning = open && timer <= warnTime;
            if (timer <= 0f)
            {
                open = !open;
                timer = open ? openTime : closedTime;
                Sfx.Play(SfxId.Door, 0.75f, open ? 1f : 0.7f);
                if (!open) Sfx.Play(SfxId.Impact, 0.5f, 0.6f);
            }
            if (warning && Mathf.Repeat(timer, 0.25f) > 0.125f && Mathf.Repeat(timer + Time.deltaTime, 0.25f) <= 0.125f)
                Sfx.Play(SfxId.Tick, 0.45f, 1.4f);

            bool dropping = false;
            for (int i = 0; i < parts.Length; i++)
            {
                var target = closed[i] + (open ? Vector3.up * lift : Vector3.zero);
                var p = parts[i].localPosition;
                if (!open && p.y > target.y + 0.05f) dropping = true;
                parts[i].localPosition = Vector3.MoveTowards(p, target, (open ? riseSpeed : dropSpeed) * Time.deltaTime);
            }
            if (crusher != null) crusher.armed = dropping;

            if (lightMats != null)
            {
                float k = warning || dropping ? (Mathf.PingPong(Time.time * 8f, 1f) > 0.5f ? 1f : 0.15f) : (open ? 0.2f : 0.6f);
                var c = (warning || dropping ? new Color(1f, 0.35f, 0.2f) : (open ? new Color(0.4f, 0.9f, 0.6f) : new Color(1f, 0.55f, 0.25f))) * (2.2f * k);
                foreach (var m in lightMats) if (m != null) m.SetColor("_EmissionColor", c);
            }
        }
    }
}
