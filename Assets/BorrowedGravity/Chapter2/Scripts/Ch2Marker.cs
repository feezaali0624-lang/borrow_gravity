using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Gameplay marker exported from Blender (an Empty with custom properties such as type, level, kind).
    /// Added automatically on import by Ch2ImportPostprocessor. Query with <see cref="FindAll(string, int)"/>.
    /// </summary>
    public class Ch2Marker : MonoBehaviour
    {
        [System.Serializable]
        public struct Prop { public string key; public string value; }

        public List<Prop> props = new List<Prop>();

        public string Get(string key, string fallback = "")
        {
            foreach (var p in props) if (p.key == key) return p.value;
            return fallback;
        }

        public int GetInt(string key, int fallback = 0)
        {
            var s = Get(key);
            if (int.TryParse(s, out int i)) return i;
            if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) return Mathf.RoundToInt(f);
            return fallback;
        }

        public string Type => Get("type");
        public string Kind => Get("kind");
        public int Level => GetInt("level", 0);

        public void Set(string key, string value)
        {
            for (int i = 0; i < props.Count; i++)
                if (props[i].key == key) { props[i] = new Prop { key = key, value = value }; return; }
            props.Add(new Prop { key = key, value = value });
        }

        /// <summary>All markers of a type (e.g. "contestant_spawn"), optionally only for one level (0 = any).</summary>
        public static List<Ch2Marker> FindAll(string type, int level = 0)
        {
            var list = new List<Ch2Marker>();
            foreach (var m in Object.FindObjectsByType<Ch2Marker>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m.Type == type && (level == 0 || m.Level == level)) list.Add(m);
            return list;
        }

        void OnDrawGizmos()
        {
            Color c = Type switch
            {
                "player_start" => Color.green,
                "contestant_spawn" => new Color(1f, 0.3f, 0.3f),
                "checkpoint" => Color.cyan,
                "pickup" => Color.yellow,
                "boss" => Color.magenta,
                "hazard" => new Color(1f, 0.5f, 0f),
                "gravity_zone" => new Color(0.6f, 0.4f, 1f),
                "keypad" => Color.white,
                _ => Color.gray
            };
            Gizmos.color = c;
            if (Type == "hazard" || Type == "gravity_zone" || Type == "kill_volume")
            {
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawWireCube(Vector3.zero, Vector3.one * 2f);
            }
            else Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, 0.5f);
        }
    }
}
