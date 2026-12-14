using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// The reactor hub's 3 sockets. Each reactor part fits its own socket; once all 3 are in, the engine comes online
    /// (<see cref="AllPlaced"/> starts the launch finale). Progress lasts for one play of the level only.
    /// </summary>
    public class ReactorHub : MonoBehaviour
    {
        public const int SocketCount = 3;

        public static ReactorHub Instance { get; private set; }

        [Tooltip("Each socket's light, index 0 to 2. Light on = that part is fitted.")]
        public GameObject[] socketLights = new GameObject[SocketCount];
        [Tooltip("Turned on when all three parts are in (the engine glow).")]
        public GameObject onlineGlow;

        public int Mask { get; private set; }
        public int Count { get { int n = 0; for (int i = 0; i < SocketCount; i++) if (IsInstalled(i)) n++; return n; } }
        public bool AllInstalled => Mask == (1 << SocketCount) - 1;

        public event System.Action AllPlaced;

        void Awake()
        {
            Instance = this;
            Mask = 0;
            Refresh();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public bool IsInstalled(int index) => (Mask & (1 << index)) != 0;

        /// <summary>Fits part <paramref name="index"/> (0 to 2). False when it's already in.</summary>
        public bool Install(int index)
        {
            if (index < 0 || index >= SocketCount || IsInstalled(index)) return false;
            Mask |= 1 << index;
            Refresh();
            Sfx.Play(SfxId.Plate, 0.9f, 0.9f + Count * 0.1f);
            CoopCamera.Shake(0.25f, 0.3f);
            if (AllInstalled) AllPlaced?.Invoke();
            return true;
        }

        /// <summary>For testing: all sockets empty.</summary>
        public void ResetParts()
        {
            Mask = 0;
            Refresh();
        }

        void Refresh()
        {
            for (int i = 0; i < socketLights.Length && i < SocketCount; i++)
                if (socketLights[i] != null) socketLights[i].SetActive(IsInstalled(i));
            if (onlineGlow != null) onlineGlow.SetActive(AllInstalled);
        }
    }
}
