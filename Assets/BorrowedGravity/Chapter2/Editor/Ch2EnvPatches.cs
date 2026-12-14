using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorrowGravity.Chapter2.EditorTools
{
    /// <summary>
    /// Hand-placed geometry patches for the Chapter 2 station, kept under Station/__EnvPatches.
    /// The docking bay's west tunnel (hangar airlock -> bay) is lower and narrower than the door frames at
    /// both ends, so you could see into the black void around its mouths. Collar plates close those gaps.
    /// Re-applied on every save of the scene (see <see cref="Ch2ColliderFix"/>), so a rebuild keeps them.
    /// </summary>
    public static class Ch2EnvPatches
    {
        const string RootName = "__EnvPatches";

        [MenuItem("BorrowGravity/Chapter 2/Apply Environment Patches")]
        public static void Apply()
        {
            var station = GameObject.Find("Station");
            if (station == null) return;
            var old = station.transform.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(RootName).transform;
            root.SetParent(station.transform, false);

            var trim = FindMaterial("M_Z1_DockingBay_Trim");
            var accent = FindMaterial("M_Z1_DockingBay_Accent");

            // Tunnel: x -40.4..-15.7, floor y 0, ceiling y 2.87, walls z +-3.42.
            const float ceil = 2.87f, halfW = 3.42f;
            foreach (var end in new[] { (x: -40.4f, outward: -1f), (x: -15.71f, outward: 1f) })
            {
                float px = end.x - end.outward * 0.06f; // just inside the tunnel mouth
                // header above the tunnel up to the top of the frame
                Plate(root, "Collar_Header", new Vector3(px, (ceil + 4.9f) * 0.5f, 0f), new Vector3(0.12f, 4.9f - ceil, halfW * 2f + 2.6f), trim);
                // jambs left and right of the tunnel
                foreach (float side in new[] { -1f, 1f })
                    Plate(root, "Collar_Jamb", new Vector3(px, (ceil - 0.9f) * 0.5f, side * (halfW + 0.65f)), new Vector3(0.12f, ceil + 0.9f, 1.3f), trim);
                // threshold plate bridging the floor seam
                Plate(root, "Collar_Threshold", new Vector3(end.x + end.outward * 0.55f, -0.03f, 0f), new Vector3(1.4f, 0.1f, halfW * 2f + 0.4f), accent);
                // glowing lintel strip so the mouth reads as a doorway
                Plate(root, "Collar_Light", new Vector3(px - end.outward * 0.01f, ceil + 0.08f, 0f), new Vector3(0.1f, 0.12f, halfW * 2f), accent, collider: false);
            }
            // dress the bare tunnel: structural ribs every 4 m, a skirting stripe and a ceiling light run
            var ribs = new GameObject("Tunnel_Dressing").transform;
            ribs.SetParent(root, false);
            for (float x = -38f; x <= -18f; x += 4f)
            {
                foreach (float side in new[] { -1f, 1f })
                    Plate(ribs, "Rib_Wall", new Vector3(x, ceil * 0.5f, side * (halfW - 0.12f)), new Vector3(0.45f, ceil, 0.24f), trim);
                Plate(ribs, "Rib_Ceiling", new Vector3(x, ceil - 0.12f, 0f), new Vector3(0.45f, 0.24f, halfW * 2f), trim);
            }
            foreach (float side in new[] { -1f, 1f })
                Plate(ribs, "Skirting", new Vector3(-28.05f, 0.18f, side * (halfW - 0.05f)), new Vector3(24.6f, 0.36f, 0.1f), accent, collider: false);
            Plate(ribs, "Ceiling_Light", new Vector3(-28.05f, ceil - 0.03f, 0f), new Vector3(24.6f, 0.05f, 0.5f), accent, collider: false);
            RemoveStrays(station.transform);
            int panes = Ch2GlassBake.Bake(station.transform, root);
            Debug.Log($"[Ch2EnvPatches] {panes} breakable glass panes.");
            EditorSceneManager.MarkSceneDirty(station.scene);
            Debug.Log("[Ch2EnvPatches] Tunnel collars placed.");
        }

        public static bool Missing()
        {
            var station = GameObject.Find("Station");
            return station != null && (station.transform.Find(RootName) == null || HasStrays(station.transform));
        }

        // Stray meshes in the imported zones that don't belong to the level (the user asked for them gone):
        // a white cylinder floating over the corridor between the docking bay and the Kitchen.
        static readonly string[] Strays = { "Panic_Bot" };

        static bool IsStray(Transform t)
        {
            foreach (var s in Strays) if (t.name.StartsWith(s, System.StringComparison.Ordinal)) return true;
            return false;
        }

        static bool HasStrays(Transform station)
        {
            foreach (var t in station.GetComponentsInChildren<Transform>(true)) if (IsStray(t) && t.gameObject.activeSelf) return true;
            return false;
        }

        public static void RemoveStrays(Transform station)
        {
            foreach (var t in station.GetComponentsInChildren<Transform>(true))
                if (t != null && IsStray(t))
                {
                    if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject)) t.gameObject.SetActive(false); // can't delete inside a model instance
                    else Object.DestroyImmediate(t.gameObject);
                }
        }

        static void Plate(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        static Material FindMaterial(string name)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Material"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && m.name == name) return m;
            }
            return null;
        }
    }
}
