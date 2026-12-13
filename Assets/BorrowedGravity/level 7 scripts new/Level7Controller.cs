using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity
{
    /// <summary>
    /// Level 7 root controller. Put it on the "level 7" GameObject (the parent of the sockets).
    ///  - Finds the socket lights automatically: children named "Light_0", "Light_1", "Light_2".
    ///  - Test keys (Editor and build): 1 / 2 / 3 install that part, R resets all parts.
    ///  - Reacts when the finale launches (put your level-complete logic in OnLevelComplete).
    /// </summary>
    public class Level7Controller : MonoBehaviour
    {
        [Tooltip("Turn on to use the 1/2/3/R test keys.")]
        public bool testKeys = true;

        ReactorHub hub;
        Level7Finale finale;

        void Awake()
        {
            hub = GetComponentInChildren<ReactorHub>(true);
            finale = GetComponentInChildren<Level7Finale>(true);

            if (hub != null && (hub.socketLights == null || hub.socketLights.Length == 0))
            {
                hub.socketLights = new GameObject[ReactorHub.SocketCount];
                for (int i = 0; i < ReactorHub.SocketCount; i++)
                {
                    var t = FindChild(transform, "Light_" + i);
                    hub.socketLights[i] = t != null ? t.gameObject : null;
                }
            }
        }

        void OnEnable()
        {
            if (finale != null) finale.Launched += OnLevelComplete;
        }

        void OnDisable()
        {
            if (finale != null) finale.Launched -= OnLevelComplete;
        }

        void Update()
        {
            if (!testKeys || hub == null) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame) hub.Install(0);
            if (kb.digit2Key.wasPressedThisFrame) hub.Install(1);
            if (kb.digit3Key.wasPressedThisFrame) hub.Install(2);
            if (kb.rKey.wasPressedThisFrame) hub.ResetParts();
        }

        void OnLevelComplete()
        {
            Debug.Log("Level 7 complete.");
            // TODO: call your stage-complete logic here (StageManager / GameFlow).
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
