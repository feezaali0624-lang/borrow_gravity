using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Hub socket. Put it on a GameObject with a trigger collider (Is Trigger ON).
    /// When a player carrying the matching part (ReactorPart.Carried) enters, the part is installed into ReactorHub.
    /// Socket Index: 0, 1 or 2.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ReactorSocket : MonoBehaviour
    {
        [Range(0, 2)] public int socketIndex;

        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerController>() == null) return;
            if (ReactorHub.Instance == null) return;

            var part = ReactorPart.Carried;
            if (part == null) return;

            if (part.partIndex != socketIndex)
            {
                GameUI.ShowHint("This part doesn't fit this socket.", 2f);
                return;
            }
            if (ReactorHub.Instance.IsInstalled(socketIndex)) return;

            ReactorHub.Instance.Install(socketIndex);
            part.Consume();
            GameUI.ShowMessage("Part " + (socketIndex + 1) + " installed.", 2.5f);
        }
    }
}