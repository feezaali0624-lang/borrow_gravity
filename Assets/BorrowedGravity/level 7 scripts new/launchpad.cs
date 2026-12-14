using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// The launch pad (trigger collider). Once the engine is online, stepping onto it launches the ship and ends the level.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LaunchPad : MonoBehaviour
    {
        float nextNag;

        void Reset() => GetComponent<Collider>().isTrigger = true;
        void Awake() => GetComponent<Collider>().isTrigger = true;

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerController>() == null) return;
            var finale = Level7Finale.Instance;
            if (finale != null && finale.Running) { finale.Launch(); return; }
            if (Time.time < nextNag) return;
            nextNag = Time.time + 4f;
            GameUI.ShowMessage("The engine is off. Put all 3 reactor parts in the 3 pillars by the ship first.", 2.5f);
        }
    }
}
