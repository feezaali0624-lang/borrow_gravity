using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// The replacement engine sitting in the Stage 2 vault. Walk up to it and it lifts off its cradle, spins once and
    /// shrinks into the player's pack. Until then the finish beacon stays shut (use this as the goal's extraCondition).
    /// </summary>
    public class EnginePickup : SignalSource, IResettable
    {
        public int section;
        public Transform visual;
        public float pickupRange = 2.6f;
        public string pickedMessage = "Engine secured! Step into the exit beacon.";
        public string objectiveAfter = "Reach the Exit Beacon";
        public Light glow;

        bool taken;
        float takenAt = -1f;
        Vector3 startPos, startScale;
        Quaternion startRot;
        Transform holder;

        public override bool IsOn => taken;
        public int Section => section;

        void Awake()
        {
            if (visual == null) visual = transform;
            startPos = visual.position;
            startRot = visual.rotation;
            startScale = visual.localScale;
        }

        void Update()
        {
            if (!taken)
            {
                // a slow bob so it reads as the thing to grab
                float t = Time.time;
                visual.position = startPos + Vector3.up * (0.15f + Mathf.Sin(t * 2f) * 0.12f);
                visual.rotation = startRot * Quaternion.Euler(0f, Mathf.Sin(t * 0.8f) * 12f, 0f);
                if (glow != null) glow.intensity = 2.2f + Mathf.Sin(t * 3f) * 0.6f;
                var sm = StageManager.Instance;
                if (sm != null && sm.State != StageState.Playing) return;
                foreach (var p in Players.All)
                {
                    if (p == null || !p.InputEnabled) continue;
                    if ((p.transform.position - startPos).sqrMagnitude > pickupRange * pickupRange) continue;
                    Take(p);
                    break;
                }
                return;
            }
            if (holder == null) return;
            float k = Mathf.Clamp01((Time.time - takenAt) / 0.9f);
            Vector3 target = holder.position + holder.up * 1.1f;
            visual.position = Vector3.Lerp(visual.position, target, 1f - Mathf.Exp(-10f * Time.deltaTime));
            visual.rotation = startRot * Quaternion.Euler(0f, k * 540f, 0f);
            visual.localScale = startScale * Mathf.Lerp(1f, 0.05f, k * k);
            if (glow != null) glow.intensity = Mathf.Lerp(4f, 0f, k);
            if (k >= 1f) visual.gameObject.SetActive(false);
        }

        void Take(PlayerController p)
        {
            taken = true;
            takenAt = Time.time;
            holder = p.transform;
            foreach (var c in visual.GetComponentsInChildren<Collider>()) c.enabled = false;
            Sfx.Play(SfxId.Success, 0.8f, 1.1f);
            GameUI.ShowMessage(pickedMessage, 3f);
            GameUI.SetObjective(HudObjective.FindEngine, objectiveAfter);
        }

        public void ResetState()
        {
            // the engine stays in the pack once taken; respawning never takes it away
        }
    }
}
