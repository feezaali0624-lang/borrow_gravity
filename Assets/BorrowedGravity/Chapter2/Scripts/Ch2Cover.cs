using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Scatters cover through the six halls at start: cargo containers, shield panels, server racks and power
    /// cells from the station art set. Every spot is checked against the real geometry (empty floor, clearance
    /// all round so nobody gets wedged) and kept away from doors, keypads, lockers, terminals, checkpoints and
    /// robot spawns. A fixed seed keeps the layout the same every run.
    /// </summary>
    public static class Ch2Cover
    {
        struct Kind
        {
            public string prefab;
            public Vector3 half;   // half footprint (x, z) and half height
            public float weight;
        }

        static readonly Kind[] Kinds =
        {
            new Kind { prefab = "CoverContainer", half = new Vector3(3.05f, 1.35f, 1.36f), weight = 1.2f },
            new Kind { prefab = "CoverPanel", half = new Vector3(1.17f, 1.33f, 0.2f), weight = 2.2f },
            new Kind { prefab = "CoverRack", half = new Vector3(0.52f, 1.18f, 0.45f), weight = 1.2f },
            new Kind { prefab = "CoverCell", half = new Vector3(0.3f, 0.6f, 0.3f), weight = 0.8f },
        };

        /// <param name="halls">x ranges of the halls (min, max).</param>
        /// <param name="avoid">points that must stay clear (radius 3.5 m).</param>
        public static int Populate(Vector2[] halls, List<Vector3> avoid, float[] doorX)
        {
            var root = new GameObject("Cover (generated)").transform;
            int total = 0;
            const int mask = ~(1 << 2);
            for (int hIndex = 0; hIndex < halls.Length; hIndex++)
            {
                var rng = new System.Random(4217 + hIndex * 31);
                float x0 = halls[hIndex].x, x1 = halls[hIndex].y, xc = (x0 + x1) * 0.5f;
                // hall width: widest reading across several sample lines (a central machine can block one)
                float zMin = 0f, zMax = 0f;
                for (float sx = x0 + 3f; sx <= x1 - 3f; sx += 3f)
                    for (float sz = -6f; sz <= 6f; sz += 6f)
                    {
                        var o = new Vector3(sx, 1.2f, sz);
                        if (Physics.CheckSphere(o, 0.3f, mask, QueryTriggerInteraction.Ignore)) continue;
                        zMin = Mathf.Min(zMin, sz - Reach(o, Vector3.back));
                        zMax = Mathf.Max(zMax, sz + Reach(o, Vector3.forward));
                    }
                var spots = new List<Vector3>();
                for (float x = x0 + 4f; x <= x1 - 4f; x += 2f)
                    for (float z = zMin + 2.2f; z <= zMax - 2.2f; z += 2f)
                        spots.Add(new Vector3(x + (float)rng.NextDouble() - 0.5f, 0f, z + (float)rng.NextDouble() - 0.5f));
                Shuffle(spots, rng);
                float area = (x1 - x0) * (zMax - zMin);
                int want = Mathf.Clamp(Mathf.RoundToInt(area / 40f), 5, 12);
                var placed = new List<Vector3>();
                foreach (var spot in spots)
                {
                    if (placed.Count >= want) break;
                    bool clear = true;
                    foreach (var p in placed) if ((p - spot).sqrMagnitude < 4.5f * 4.5f) { clear = false; break; }
                    foreach (var p in avoid) if (Flat(p - spot).sqrMagnitude < 3.5f * 3.5f) { clear = false; break; }
                    foreach (var dx in doorX) if (Mathf.Abs(spot.x - dx) < 5f && Mathf.Abs(spot.z) < 5f) { clear = false; break; }
                    if (!clear) continue;
                    // floor under the spot, at ground level
                    if (!Physics.Raycast(spot + Vector3.up * 1.5f, Vector3.down, out var floor, 2.2f, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (Mathf.Abs(floor.point.y) > 0.3f || floor.normal.y < 0.95f) continue;
                    var kind = Pick(rng);
                    float yaw = rng.Next(2) == 0 ? 0f : 90f;
                    // panels face the long axis of the hall so they block shots along it
                    if (kind.prefab == "CoverPanel") yaw = rng.Next(3) == 0 ? 0f : 90f;
                    var rot = Quaternion.Euler(0f, yaw + (float)(rng.NextDouble() * 10 - 5), 0f);
                    var half = new Vector3(kind.half.x + 0.7f, kind.half.y - 0.2f, kind.half.z + 0.7f); // 0.7 m walking room all round
                    var center = new Vector3(spot.x, floor.point.y + 0.25f + half.y, spot.z);
                    if (Physics.CheckBox(center, half, rot, mask, QueryTriggerInteraction.Ignore)) continue;
                    var prefab = Resources.Load<GameObject>("Ch2Props/" + kind.prefab);
                    if (prefab == null) continue;
                    var go = Object.Instantiate(prefab, new Vector3(spot.x, floor.point.y, spot.z), rot, root);
                    go.name = kind.prefab;
                    foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = true;
                    Soften(go);
                    // a few cells come in small clusters
                    if (kind.prefab == "CoverCell")
                        for (int k = 0; k < 2; k++)
                        {
                            var off = rot * new Vector3(k == 0 ? 0.75f : -0.2f, 0f, k == 0 ? 0.1f : 0.75f);
                            var extra = Object.Instantiate(prefab, go.transform.position + off, Quaternion.Euler(0f, rng.Next(360), 0f), root);
                            extra.name = kind.prefab;
                            Soften(extra);
                        }
                    placed.Add(spot);
                    total++;
                }
            }
            return total;
        }

        static readonly Dictionary<Material, Material> softened = new Dictionary<Material, Material>();

        /// <summary>The art set's shield panels glow hard; as scattered cover they would blind you, so tone glow down.</summary>
        static void Soften(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("_EmissionColor") || !m.IsKeywordEnabled("_EMISSION")) continue;
                    if (!softened.TryGetValue(m, out var soft))
                    {
                        soft = new Material(m) { name = m.name + " (cover)", hideFlags = HideFlags.HideAndDontSave };
                        soft.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * 0.12f);
                        softened[m] = soft;
                    }
                    mats[i] = soft;
                }
                r.sharedMaterials = mats;
            }
        }

        static float Reach(Vector3 from, Vector3 dir)
        {
            return Physics.Raycast(from, dir, out var hit, 24f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hit.distance : 12f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static Kind Pick(System.Random rng)
        {
            float sum = 0f;
            foreach (var k in Kinds) sum += k.weight;
            float r = (float)rng.NextDouble() * sum;
            foreach (var k in Kinds) { if (r < k.weight) return k; r -= k.weight; }
            return Kinds[0];
        }

        static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
