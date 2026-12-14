using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// A reactor hub socket (trigger collider). Walking into any socket fits every part you carry into its own socket.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ReactorSocket : MonoBehaviour
    {
        [Range(0, 2)] public int socketIndex;
        [Tooltip("Where a fitted part sits (local to the socket). Its glowing core is shown on top of the pillar.")]
        public float partHeight = 1.6f;
        float nextNag;

        static readonly List<ReactorSocket> all = new List<ReactorSocket>();
        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        /// <summary>Puts the part's model on top of its own socket, spinning, so the hub shows what's in.</summary>
        static void Mount(ReactorPart part)
        {
            if (part.visual == null) return;
            foreach (var s in all)
            {
                if (s.socketIndex != part.partIndex) continue;
                var v = part.visual.transform;
                v.SetParent(s.transform, true);
                v.position = s.transform.position + Vector3.up * s.partHeight;
                part.visual.SetActive(true);
                var spin = v.gameObject.AddComponent<Rotator>();
                spin.axis = Vector3.up;
                spin.degreesPerSecond = 90f;
                return;
            }
        }

        void Reset() => GetComponent<Collider>().isTrigger = true;
        void Awake() => GetComponent<Collider>().isTrigger = true;

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerController>() == null) return;
            var hub = ReactorHub.Instance;
            if (hub == null || hub.AllInstalled) return;
            var parts = new List<ReactorPart>(ReactorPart.CarriedParts);
            int fitted = 0;
            foreach (var part in parts)
                if (hub.Install(part.partIndex)) { Mount(part); part.Consume(); fitted++; }
            if (hub.AllInstalled) return; // the finale takes over from here
            if (fitted > 0) GameUI.ShowMessage("Reactor part fitted: " + hub.Count + " of 3. Still need: " + ReactorPart.Missing() + ".", 2.5f);
            else if (Time.time >= nextNag)
            {
                nextNag = Time.time + 4f;
                GameUI.ShowMessage(hub.Count + " of 3 reactor parts fitted. Still need: " + ReactorPart.Missing() + ".", 2.5f);
            }
        }
    }
}
