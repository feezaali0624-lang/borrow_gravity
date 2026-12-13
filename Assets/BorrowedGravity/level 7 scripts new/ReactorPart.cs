using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Engine part pickup. Only one part can be carried at a time. On respawn the part drops back to its spot.
    /// Needs a trigger collider (Is Trigger ON).
    /// </summary>
    public class ReactorPart : MonoBehaviour
    {
        public static ReactorPart Carried { get; private set; }

        [Range(0, 2)] public int partIndex;
        [Tooltip("Visual of the part (mesh). It hides while carried.")]
        public GameObject visual;

        PlayerController carrier;
        float pickedTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Carried = null;

        void Start()
        {
            // already installed in an earlier session: don't show it again
            if (ReactorHub.Instance != null && ReactorHub.Instance.IsInstalled(partIndex))
                gameObject.SetActive(false);
        }

        void Update()
        {
            // player respawned while carrying: the part goes back to its spot
            if (Carried == this && carrier != null && carrier.LastRespawnTime > pickedTime)
                Drop();
        }

        void OnTriggerEnter(Collider other)
        {
            if (Carried != null) return;
            var p = other.GetComponentInParent<PlayerController>();
            if (p == null) return;

            Carried = this;
            carrier = p;
            pickedTime = Time.time;
            if (visual != null) visual.SetActive(false);
            GameUI.ShowMessage("Part " + (partIndex + 1) + " collected. Take it to the hub.", 3f);
        }

        public void Drop()
        {
            if (Carried == this) Carried = null;
            carrier = null;
            if (visual != null) visual.SetActive(true);
        }

        /// <summary>Called after the part is installed in a socket.</summary>
        public void Consume()
        {
            if (Carried == this) Carried = null;
            gameObject.SetActive(false);
        }
    }
}