using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// A pane of glass that shatters when shot: the pane disappears and breaks into shards radiating from the
    /// hit point (smaller near it, bigger at the rim), which fly off along the shot, tumble, fall and fade.
    /// Panes are cut out of the station's glass by the editor bake (Ch2GlassBake), one object per pane.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class Ch2Glass : MonoBehaviour
    {
        const int Spokes = 9, Rings = 3, MaxLive = 160;
        static int live;
        static Material shardMat;

        public bool Broken { get; private set; }

        public void Break(Vector3 point, Vector3 shotDir)
        {
            if (Broken) return;
            Broken = true;
            var mr = GetComponent<MeshRenderer>();
            var mesh = GetComponent<MeshFilter>().sharedMesh;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            mr.enabled = false;

            // the pane's plane: area-weighted normal of its triangles, in world space
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            var w = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) w[i] = transform.TransformPoint(verts[i]);
            Vector3 n = Vector3.zero;
            for (int t = 0; t < tris.Length; t += 3)
            {
                var cr = Vector3.Cross(w[tris[t + 1]] - w[tris[t]], w[tris[t + 2]] - w[tris[t]]);
                if (Vector3.Dot(cr, n) < 0f) cr = -cr;
                n += cr;
            }
            if (n.sqrMagnitude < 1e-8f) n = -shotDir;
            n.Normalize();
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(n, u);

            // its outline as a 2D rectangle in that plane
            Vector3 origin = mr.bounds.center;
            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            foreach (var p in w)
            {
                var d = p - origin;
                float a = Vector3.Dot(d, u), b = Vector3.Dot(d, v);
                minU = Mathf.Min(minU, a); maxU = Mathf.Max(maxU, a); minV = Mathf.Min(minV, b); maxV = Mathf.Max(maxV, b);
            }
            var hit = new Vector2(Mathf.Clamp(Vector3.Dot(point - origin, u), minU, maxU), Mathf.Clamp(Vector3.Dot(point - origin, v), minV, maxV));
            float reach = new Vector2(Mathf.Max(maxU - hit.x, hit.x - minU), Mathf.Max(maxV - hit.y, hit.y - minV)).magnitude;
            var rect = new[] { new Vector2(minU, minV), new Vector2(maxU, minV), new Vector2(maxU, maxV), new Vector2(minU, maxV) };

            if (shardMat == null)
            {
                shardMat = new Material(mr.sharedMaterial) { name = "Glass shard" };
                if (shardMat.HasProperty("_Cull")) shardMat.SetFloat("_Cull", 0f);
            }

            // spider-web pattern: spokes from the hit point, rings at growing distances
            float[] angles = new float[Spokes];
            float a0 = Random.value * 360f;
            for (int i = 0; i < Spokes; i++) angles[i] = (a0 + (i + Random.Range(-0.3f, 0.3f)) * 360f / Spokes) * Mathf.Deg2Rad;
            float[] radii = { 0f, reach * 0.18f, reach * 0.45f, reach * 1.5f };
            Vector3 hitWorld = origin + u * hit.x + v * hit.y;
            Vector3 away = Vector3.Dot(shotDir, n) >= 0f ? n : -n;
            int made = 0;
            for (int ring = 0; ring < Rings; ring++)
            for (int s = 0; s < Spokes; s++)
            {
                if (live >= MaxLive) break;
                float r0 = radii[ring] * Random.Range(0.9f, 1.1f), r1 = radii[ring + 1] * Random.Range(0.85f, 1.1f);
                float t0 = angles[s], t1 = angles[(s + 1) % Spokes] + (s == Spokes - 1 ? Mathf.PI * 2f : 0f);
                var poly = new List<Vector2>
                {
                    hit + Dir(t0) * r0, hit + Dir(t0) * r1, hit + Dir((t0 + t1) * 0.5f) * r1 * 1.04f, hit + Dir(t1) * r1, hit + Dir(t1) * r0,
                };
                poly = Clip(poly, rect);
                if (poly.Count < 3 || Area(poly) < 0.0004f) continue;
                Spawn(poly, origin, u, v, n, hitWorld, away, shotDir);
                made++;
            }
            Ch2Audio.PlayAt(Ch2Sound.Glass, point, 0.9f, 40f);
            Ch2Fx.Impact(point, -shotDir, new Color(0.75f, 0.95f, 1f), false);
        }

        static Vector2 Dir(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

        void Spawn(List<Vector2> poly, Vector3 origin, Vector3 u, Vector3 v, Vector3 n, Vector3 hitWorld, Vector3 away, Vector3 shotDir)
        {
            Vector2 c = Vector2.zero;
            foreach (var p in poly) c += p;
            c /= poly.Count;
            Vector3 centre = origin + u * c.x + v * c.y;
            var go = new GameObject("Glass shard");
            go.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(n, v));
            // a flat polygon, both faces, in the shard's local space (x = u, y = v, z = n)
            int k = poly.Count;
            var mv = new Vector3[k * 2];
            for (int i = 0; i < k; i++) { var p = poly[i] - c; mv[i] = new Vector3(p.x, p.y, 0.004f); mv[k + i] = new Vector3(p.x, p.y, -0.004f); }
            var tri = new List<int>();
            for (int i = 1; i < k - 1; i++) { tri.Add(0); tri.Add(i); tri.Add(i + 1); tri.Add(k); tri.Add(k + i + 1); tri.Add(k + i); }
            var m = new Mesh { vertices = mv, triangles = tri.ToArray() };
            m.RecalculateNormals();
            m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = shardMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(Mathf.Max(0.04f, m.bounds.size.x), Mathf.Max(0.04f, m.bounds.size.y), 0.03f);
            go.layer = 2; // Ignore Raycast: shards never block shots or the player's ground check
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            float near = 1f / (1f + (centre - hitWorld).magnitude * 1.5f);
            rb.linearVelocity = away * Random.Range(1.5f, 4f) * (0.4f + near) + shotDir * Random.Range(0.5f, 2f) + Random.insideUnitSphere * 1.2f + Vector3.down * 0.5f;
            rb.angularVelocity = Random.insideUnitSphere * 12f;
            go.AddComponent<Shard>();
        }

        /// <summary>Clips a polygon to a convex rectangle (Sutherland–Hodgman).</summary>
        static List<Vector2> Clip(List<Vector2> poly, Vector2[] rect)
        {
            for (int e = 0; e < 4 && poly.Count > 0; e++)
            {
                Vector2 a = rect[e], b = rect[(e + 1) % 4];
                var outp = new List<Vector2>();
                for (int i = 0; i < poly.Count; i++)
                {
                    Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
                    bool pin = Side(a, b, p) >= 0f, qin = Side(a, b, q) >= 0f;
                    if (pin) outp.Add(p);
                    if (pin != qin)
                    {
                        float sp = Side(a, b, p), sq = Side(a, b, q);
                        outp.Add(Vector2.Lerp(p, q, sp / (sp - sq)));
                    }
                }
                poly = outp;
            }
            return poly;
        }

        static float Side(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        static float Area(List<Vector2> p)
        {
            float s = 0f;
            for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; s += a.x * b.y - b.x * a.y; }
            return Mathf.Abs(s) * 0.5f;
        }

        sealed class Shard : MonoBehaviour
        {
            float born, life;
            Vector3 scale;

            void Start()
            {
                live++;
                born = Time.time;
                life = Random.Range(2.2f, 3.4f);
                scale = transform.localScale;
            }

            void Update()
            {
                float age = Time.time - born;
                if (age > life - 0.6f) transform.localScale = scale * Mathf.Clamp01((life - age) / 0.6f);
                if (age > life) Destroy(gameObject);
            }

            void OnDestroy()
            {
                live--;
                var mf = GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            }
        }
    }
}
