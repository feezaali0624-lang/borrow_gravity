using UnityEngine;

namespace BorrowGravity
{
    /// <summary>Hub ke 3 sockets. Parts kisi bhi order mein lagte hain. Har socket ki light on hoti hai.</summary>
    public class ReactorHub : MonoBehaviour
    {
        public const int SocketCount = 3;
        const string SaveKey = "BG_L7_Parts";

        public static ReactorHub Instance { get; private set; }

        [Tooltip("Har socket ki light, index 0 se 2 tak. Light on = part lag chuka hai.")]
        public GameObject[] socketLights = new GameObject[SocketCount];

        public int Mask { get; private set; }
        public bool AllInstalled => Mask == (1 << SocketCount) - 1;
        public event System.Action AllPlaced;

        void Awake()
        {
            Instance = this;
            Mask = PlayerPrefs.GetInt(SaveKey, 0);
            Refresh();
        }

        public bool IsInstalled(int index) => (Mask & (1 << index)) != 0;

        /// <summary>Part index (0 to 2) ko socket mein lagata hai. Dobara lagane par false.</summary>
        public bool Install(int index)
        {
            if (index < 0 || index >= SocketCount || IsInstalled(index)) return false;

            Mask |= 1 << index;
            PlayerPrefs.SetInt(SaveKey, Mask);
            PlayerPrefs.Save();
            Refresh();

            if (AllInstalled) AllPlaced?.Invoke();
            return true;
        }

        /// <summary>Testing ke liye: sab sockets khali.</summary>
        public void ResetParts()
        {
            Mask = 0;
            PlayerPrefs.DeleteKey(SaveKey);
            Refresh();
        }

        void Refresh()
        {
            for (int i = 0; i < socketLights.Length && i < SocketCount; i++)
                if (socketLights[i] != null) socketLights[i].SetActive(IsInstalled(i));
        }
    }
}
