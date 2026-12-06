using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// A contestant, drone or boss that can be shot. Flashes when hit; at 0 health it stops colliding, tips over,
    /// shrinks and disappears. (No AI yet: they stand where they were placed.)
    /// Hooks for the code system: <see cref="isCodeCarrier"/> / <see cref="codeDigit"/> and the <see cref="Died"/> event.
    /// </summary>
    public class Ch2Enemy : MonoBehaviour
    {
        public float maxHealth = 75f;
        public bool isCodeCarrier;
        public int codeDigit = -1;
        public event System.Action<Ch2Enemy> Died;

        public float Health { get; private set; }
        public bool Dead { get; private set; }

        Renderer[] rends;
        MaterialPropertyBlock mpb;
        float flashUntil, deathTime;
        Vector3 startScale;
        Quaternion fallFrom, fallTo;

        void Awake()
        {
            Health = maxHealth;
            rends = GetComponentsInChildren<Renderer>();
            mpb = new MaterialPropertyBlock();
            startScale = transform.localScale;
        }

        public void TakeDamage(float amount, Vector3 at)
        {
            if (Dead) return;
            Health -= amount;
            flashUntil = Time.time + 0.08f;
            SetFlash(true);
            if (Health <= 0f) Die();
        }

        void Die()
        {
            Dead = true;
            deathTime = Time.time;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            fallFrom = transform.rotation;
            fallTo = Quaternion.AngleAxis(85f, transform.right) * transform.rotation;
            Died?.Invoke(this);
        }

        void Update()
        {
            if (flashUntil > 0f && Time.time >= flashUntil) { flashUntil = 0f; SetFlash(false); }
            if (!Dead) return;
            float k = (Time.time - deathTime) / 0.9f;
            transform.rotation = Quaternion.Slerp(fallFrom, fallTo, Mathf.Clamp01(k * 2f));
            transform.localScale = startScale * Mathf.Clamp01(1.4f - k);
            if (k >= 1.4f) gameObject.SetActive(false);
        }

        void SetFlash(bool on)
        {
            foreach (var r in rends)
            {
                r.GetPropertyBlock(mpb);
                if (on) mpb.SetColor("_EmissionColor", new Color(1f, 0.35f, 0.2f) * 3f);
                else mpb.Clear();
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
