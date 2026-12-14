using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity
{
    /// <summary>
    /// Level 7 root controller (on the level's root). Finds the socket lights (children named "Light_0".."Light_2" or
    /// "light 0".."light 2") and, with testKeys on, lets 1 / 2 / 3 fit a part and R empty the hub (editor only).
    /// </summary>
    public class Level7Controller : MonoBehaviour
    {
        [Tooltip("Editor only: 1/2/3 fit that part, R empties the hub.")]
        public bool testKeys;

        ReactorHub hub;

        void Awake()
        {
            hub = GetComponentInChildren<ReactorHub>(true);
            if (hub != null && (hub.socketLights == null || hub.socketLights.Length == 0 || hub.socketLights[0] == null))
            {
                hub.socketLights = new GameObject[ReactorHub.SocketCount];
                for (int i = 0; i < ReactorHub.SocketCount; i++)
                {
                    var t = FindChild(transform, "Light_" + i) ?? FindChild(transform, "light " + i);
                    hub.socketLights[i] = t != null ? t.gameObject : null;
                }
            }
        }

        void Update()
        {
            if (!Application.isEditor || !testKeys || hub == null) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) hub.Install(0);
            if (kb.digit2Key.wasPressedThisFrame) hub.Install(1);
            if (kb.digit3Key.wasPressedThisFrame) hub.Install(2);
            if (kb.rKey.wasPressedThisFrame) hub.ResetParts();
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }
    }
}
