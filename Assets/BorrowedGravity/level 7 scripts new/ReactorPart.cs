using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// A reactor part to pick up: walk into it. You can carry several at once; they stay with you if you respawn,
    /// and go into the hub's sockets when you walk into it. Needs a trigger collider.
    /// </summary>
    public class ReactorPart : MonoBehaviour
    {
        static readonly List<ReactorPart> carried = new List<ReactorPart>();

        /// <summary>Parts the player is carrying right now.</summary>
        public static IReadOnlyList<ReactorPart> CarriedParts => carried;

        /// <summary>The first carried part (kept for older code).</summary>
        public static ReactorPart Carried => carried.Count > 0 ? carried[0] : null;

        [Range(0, 2)] public int partIndex;
        [Tooltip("Visual of the part (mesh). It hides while carried.")]
        public GameObject visual;
        [Tooltip("Optional piece shown in the player's hands while carried.")]
        public GameObject handPiece;
        public float spinSpeed = 70f;

        PlayerController carrier;
        bool warnedMissed;
        LineRenderer beam;

        static readonly float[] PassedBy = { 30f, 20f, 8f };
        static readonly string[] Where = { "in the Warden's arena", "on the high deck", "on the ship deck, near the end" };

        void Start()
        {
            // a tall light beam so the part can be seen from far away; it goes when the part is picked up
            var go = new GameObject("Beam");
            go.transform.SetParent(transform, false);
            beam = go.AddComponent<LineRenderer>();
            beam.useWorldSpace = false;
            beam.positionCount = 2;
            beam.SetPosition(0, Vector3.zero);
            beam.SetPosition(1, Vector3.up * 14f);
            beam.startWidth = 0.35f; beam.endWidth = 0.05f;
            beam.material = new Material(Shader.Find("Sprites/Default"));
            beam.startColor = new Color(1f, 0.8f, 0.35f, 0.85f);
            beam.endColor = new Color(1f, 0.8f, 0.35f, 0f);
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var glow = go.AddComponent<Light>();
            glow.type = LightType.Point; glow.range = 6f; glow.intensity = 3f; glow.color = new Color(1f, 0.8f, 0.4f);
        }

        /// <summary>Where the parts you still need are, in plain words.</summary>
        public static string Missing()
        {
            var names = new List<string>();
            foreach (var p in FindObjectsByType<ReactorPart>(FindObjectsSortMode.None))
                if (!carried.Contains(p) && (ReactorHub.Instance == null || !ReactorHub.Instance.IsInstalled(p.partIndex)))
                    names.Add(Where[Mathf.Clamp(p.partIndex, 0, 2)]);
            return string.Join(" and ", names);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => carried.Clear();

        void OnEnable()
        {
            carried.Remove(this);
            warnedMissed = false;
            if (beam != null) beam.gameObject.SetActive(true);
            if (visual != null) visual.SetActive(true);
            if (handPiece != null) handPiece.SetActive(false);
        }

        void OnDisable() => carried.Remove(this);

        void Update()
        {
            if (carried.Contains(this))
            {
                // arms stay out while there's something in them
                if (carrier != null) carrier.CarryingUntil = Time.time + 0.2f;
                return;
            }
            if (visual != null) visual.transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            // ran past it: say so once, so nobody reaches the hub a part short without knowing why
            if (!warnedMissed && StageManager.Instance != null && StageManager.Instance.State == StageState.Playing)
                foreach (var p in Players.All)
                    if (p != null && p.transform.position.x > transform.position.x + PassedBy[Mathf.Clamp(partIndex, 0, 2)])
                    {
                        warnedMissed = true;
                        GameUI.ShowMessage("You missed a reactor part " + Where[Mathf.Clamp(partIndex, 0, 2)] + ". Go back for it! (look for the light beam)", 5f);
                        break;
                    }
        }

        void OnTriggerEnter(Collider other)
        {
            if (carried.Contains(this)) return;
            var p = other.GetComponentInParent<PlayerController>();
            if (p == null) return;
            if (ReactorHub.Instance != null && ReactorHub.Instance.IsInstalled(partIndex)) return;
            carried.Add(this);
            carrier = p;
            if (visual != null) visual.SetActive(false);
            if (handPiece != null) handPiece.SetActive(true);
            Sfx.Play(SfxId.Plate, 0.8f, 1.2f);
            int have = carried.Count + (ReactorHub.Instance != null ? ReactorHub.Instance.Count : 0);
            if (beam != null) beam.gameObject.SetActive(false);
            GameUI.ShowMessage(have >= ReactorHub.SocketCount
                ? "You have all 3 reactor parts! Walk into the 3 pillars by the ship to put them in."
                : "Reactor part " + have + " of 3! Still need: " + Missing() + ".", 4f);
        }

        /// <summary>Called after the part is fitted in its socket.</summary>
        public void Consume()
        {
            carried.Remove(this);
            if (handPiece != null) handPiece.SetActive(false);
            gameObject.SetActive(false);
        }
    }
}
