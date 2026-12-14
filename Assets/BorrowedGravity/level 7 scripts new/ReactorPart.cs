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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => carried.Clear();

        void OnEnable()
        {
            carried.Remove(this);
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
            GameUI.ShowMessage(have >= ReactorHub.SocketCount
                ? "All 3 reactor parts! Take them to the hub at the ship."
                : "Reactor part " + have + " of 3. Take it to the hub at the ship.", 3f);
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
