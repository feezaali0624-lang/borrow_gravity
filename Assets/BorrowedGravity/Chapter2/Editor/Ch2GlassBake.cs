using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BorrowGravity.Chapter2.EditorTools
{
    /// <summary>
    /// Cuts the station's glass (every M_Glass sub-mesh) out of the big zone meshes into one object per pane,
    /// each with a thin collider and a <see cref="Ch2Glass"/>, so a shot can shatter just that pane.
    /// The glass slot on the source mesh is switched to an invisible material. Runs as part of the environment
    /// patches (re-applied on save), so a rebuild of the scene keeps breakable glass.
    /// </summary>
    public static class Ch2GlassBake
    {
        const string AssetPath = "Assets/BorrowedGravity/Chapter2/Generated/GlassPanes.asset";
        const string HiddenPath = "Assets/BorrowedGravity/Chapter2/Generated/M_GlassHidden.mat";
        const float MaxPane = 14f; // bigger connected sheets (none expected) stay as they are

        public static int Bake(Transform station, Transform parent)
        {
            Material glass = null;
            foreach (var r in station.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null && m.name == "M_Glass") glass = m;
            if (glass == null) glass = FindMaterial("M_Glass");
            if (glass == null) { Debug.LogWarning("[Ch2GlassBake] M_Glass not found."); return 0; }
            var hidden = Hidden();

            System.IO.Directory.CreateDirectory("Assets/BorrowedGravity/Chapter2/Generated");
            var store = AssetDatabase.LoadAssetAtPath<GlassPaneStore>(AssetPath);
            if (store == null) { store = ScriptableObject.CreateInstance<GlassPaneStore>(); AssetDatabase.CreateAsset(store, AssetPath); }
            foreach (var old in AssetDatabase.LoadAllAssetsAtPath(AssetPath))
                if (old is Mesh) Object.DestroyImmediate(old, true);

            var root = new GameObject("Glass").transform;
            root.SetParent(parent, false);
            int panes = 0;
            foreach (var mr in station.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.transform.IsChildOf(parent)) continue;
                if (InGameplay(mr.transform)) continue; // locker doors animate: leave them to the gameplay code
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mats = mr.sharedMaterials;
                bool changed = false;
                for (int sub = 0; sub < mats.Length && sub < mf.sharedMesh.subMeshCount; sub++)
                {
                    if (mats[sub] != glass && mats[sub] != hidden) continue;
                    int made = Cut(mf.sharedMesh, sub, mr.transform, glass, root, store, mr.name);
                    panes += made;
                    if (made > 0) { mats[sub] = hidden; changed = true; }
                    else mats[sub] = glass;
                }
                if (changed) mr.sharedMaterials = mats;
            }
            EditorUtility.SetDirty(store);
            AssetDatabase.SaveAssets();
            return panes;
        }

        static bool InGameplay(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name.Contains("Gameplay_Markers") || p.name.Contains("Enemies_Pickups")) return true;
            return false;
        }

        static int Cut(Mesh mesh, int sub, Transform src, Material glass, Transform root, GlassPaneStore store, string name)
        {
            var verts = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            var tris = mesh.GetTriangles(sub);
            var toWorld = src.localToWorldMatrix;

            // group triangles into connected panes (vertices welded by position)
            var weld = new Dictionary<Vector3Int, int>();
            var id = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var key = Vector3Int.RoundToInt(verts[i] * 1000f);
                if (!weld.TryGetValue(key, out int w)) weld[key] = w = weld.Count;
                id[i] = w;
            }
            var parentOf = new int[weld.Count];
            for (int i = 0; i < parentOf.Length; i++) parentOf[i] = i;
            int Find(int x) { while (parentOf[x] != x) x = parentOf[x] = parentOf[parentOf[x]]; return x; }
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = Find(id[tris[t]]);
                parentOf[Find(id[tris[t + 1]])] = a;
                parentOf[Find(id[tris[t + 2]])] = a;
            }
            var groups = new Dictionary<int, List<int>>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int g = Find(id[tris[t]]);
                if (!groups.TryGetValue(g, out var list)) groups[g] = list = new List<int>();
                list.Add(t);
            }

            int made = 0;
            foreach (var g in groups.Values)
            {
                var b = new Bounds(toWorld.MultiplyPoint3x4(verts[tris[g[0]]]), Vector3.zero);
                foreach (int t in g) for (int k = 0; k < 3; k++) b.Encapsulate(toWorld.MultiplyPoint3x4(verts[tris[t + k]]));
                if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > MaxPane) return 0; // leave this whole sub-mesh alone
            }
            foreach (var g in groups.Values)
            {
                var map = new Dictionary<int, int>();
                var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>(); var pt = new List<int>();
                var b = new Bounds(toWorld.MultiplyPoint3x4(verts[tris[g[0]]]), Vector3.zero);
                foreach (int t in g) for (int k = 0; k < 3; k++) b.Encapsulate(toWorld.MultiplyPoint3x4(verts[tris[t + k]]));
                Vector3 centre = b.center;
                foreach (int t in g)
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = tris[t + k];
                        if (!map.TryGetValue(vi, out int ni))
                        {
                            map[vi] = ni = pv.Count;
                            pv.Add(toWorld.MultiplyPoint3x4(verts[vi]) - centre);
                            pn.Add(normals.Length > vi ? toWorld.MultiplyVector(normals[vi]).normalized : Vector3.up);
                            pu.Add(uvs.Length > vi ? uvs[vi] : Vector2.zero);
                        }
                        pt.Add(ni);
                    }
                var m = new Mesh { name = $"{name} pane {made}" };
                m.SetVertices(pv); m.SetNormals(pn); m.SetUVs(0, pu); m.SetTriangles(pt, 0);
                m.RecalculateBounds();
                AssetDatabase.AddObjectToAsset(m, store);

                var go = new GameObject("GlassPane");
                go.transform.SetParent(root, false);
                go.transform.position = centre;
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = glass;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.AddComponent<MeshCollider>().sharedMesh = m; // same shape as the glass (panes are often at an angle)
                go.AddComponent<Ch2Glass>();
                go.isStatic = false;
                made++;
            }
            return made;
        }

        static Material Hidden()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(HiddenPath);
            if (m != null) return m;
            System.IO.Directory.CreateDirectory("Assets/BorrowedGravity/Chapter2/Generated");
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "M_GlassHidden" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetColor("_BaseColor", new Color(0, 0, 0, 0));
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, HiddenPath);
            return m;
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
