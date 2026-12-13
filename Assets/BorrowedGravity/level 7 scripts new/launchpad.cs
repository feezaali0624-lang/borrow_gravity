using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Launch pad trigger. Put it on the "launch area" object (needs a Box Collider with Is Trigger ON).
    /// When a player reaches it, the level 7 finale launches the ship.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LaunchPad : MonoBehaviour
    {
        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerController>() == null) return;
            if (Level7Finale.Instance != null) Level7Finale.Instance.Launch();
        }
    }
}