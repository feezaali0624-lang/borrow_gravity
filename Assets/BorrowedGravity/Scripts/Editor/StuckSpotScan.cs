using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BorrowGravity.EditorTools
{
    /// <summary>
    /// Finds the places where a player-sized capsule gets stuck on level geometry, in the open scene.
    /// For every sample point on a walkable surface it drops a capsule from jump height and checks two things:
    ///  - HUNG: it comes to rest without standing on anything (wedged between two colliders, so it can't jump);
    ///  - STUCK: it stands, but can't walk 0.4 m in any of 8 directions, even with a jump.
    /// The physics stand-in matches the player: frictionless capsule r 0.4 h 1.8, gravity x2, walk 6 m/s, jump 10 m/s.
    /// </summary>
    public static class StuckSpotScan
    {
        const float Radius = 0.4f, Height = 1.8f, Dt = 0.02f, Gravity = 9.81f * 2f;
        const int Mask = ~(1 << 2);

        public struct Spot
        {
            public Vector3 pos;
            public string kind, under;
        }

        public static List<Spot> Scan(Vector3 min, Vector3 max, float step, bool mobility = true)
        {
            var spots = new List<Spot>();
            var prevMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var go = new GameObject("__StuckScan") { hideFlags = HideFlags.HideAndDontSave };
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = Radius; cap.height = Height;
            cap.material = new PhysicsMaterial("scan") { dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicsMaterialCombine.Minimum, bounciness = 0, bounceCombine = PhysicsMaterialCombine.Minimum };
            var rb = go.AddComponent<Rigidbody>();
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.freezeRotation = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None;
            try
            {
                var hits = new RaycastHit[16];
                for (float x = min.x; x <= max.x; x += step)
                for (float z = min.z; z <= max.z; z += step)
                {
                    int n = Physics.RaycastNonAlloc(new Vector3(x, max.y, z), Vector3.down, hits, max.y - min.y, Mask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var h = hits[i];
                        if (h.normal.y < 0.7f) continue;
                        var stand = h.point + Vector3.up * (Height * 0.5f + 0.02f);
                        if (Physics.CheckCapsule(stand + Vector3.up * 0.5f, stand - Vector3.up * 0.48f, Radius - 0.02f, Mask, QueryTriggerInteraction.Ignore)) continue;
                        // drop from a jump's height onto the spot (lands like a player hopping around)
                        var drop = stand + Vector3.up * 1.2f;
                        if (Physics.CheckCapsule(drop + Vector3.up * 0.5f, drop - Vector3.up * 0.5f, Radius, Mask, QueryTriggerInteraction.Ignore)) drop = stand;
                        Place(rb, drop);
                        for (int s = 0; s < 40; s++) Step(rb, Vector3.zero);
                        var rest = rb.position;
                        bool grounded = Grounded(rest, out string under);
                        if (!grounded && Mathf.Abs(rb.linearVelocity.y) < 0.5f)
                        {
                            spots.Add(new Spot { pos = rest, kind = "HUNG", under = Touching(rest) });
                            continue;
                        }
                        if (!mobility || !grounded) continue;
                        float best = 0f;
                        for (int d = 0; d < 8 && best < 0.4f; d++)
                        {
                            float a = d * 45f * Mathf.Deg2Rad;
                            var dir = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                            for (int jump = 0; jump < 2 && best < 0.4f; jump++)
                            {
                                Place(rb, rest);
                                if (jump == 1) rb.linearVelocity = Vector3.up * 10f;
                                for (int s = 0; s < 18; s++) Step(rb, dir * 6f);
                                var moved = rb.position - rest; moved.y = 0;
                                best = Mathf.Max(best, moved.magnitude);
                            }
                        }
                        if (best < 0.4f) spots.Add(new Spot { pos = rest, kind = "STUCK", under = under + " | " + Touching(rest) });
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                Physics.simulationMode = prevMode;
            }
            return spots;
        }

        static void Place(Rigidbody rb, Vector3 p)
        {
            rb.position = p; rb.transform.position = p; rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        static void Step(Rigidbody rb, Vector3 planar)
        {
            float vy = rb.linearVelocity.y - Gravity * Dt;
            rb.linearVelocity = planar + Vector3.up * vy;
            Physics.Simulate(Dt);
        }

        static bool Grounded(Vector3 c, out string under)
        {
            under = "";
            float dist = Height * 0.5f - Radius * 0.9f + 0.12f;
            if (Physics.SphereCast(c, Radius * 0.9f, Vector3.down, out var h, dist, Mask, QueryTriggerInteraction.Ignore) && h.normal.y > 0.6f)
            {
                under = Name(h.collider);
                return true;
            }
            return false;
        }

        static string Touching(Vector3 c)
        {
            var cols = Physics.OverlapCapsule(c + Vector3.up * (Height * 0.5f - Radius), c - Vector3.up * (Height * 0.5f - Radius), Radius + 0.05f, Mask, QueryTriggerInteraction.Ignore);
            var names = new HashSet<string>();
            foreach (var col in cols) if (col.attachedRigidbody == null || !col.attachedRigidbody.name.StartsWith("__Stuck")) names.Add(Name(col));
            names.Remove("__StuckScan");
            return string.Join(", ", names);
        }

        public static string Name(Collider c)
        {
            var t = c.transform;
            string n = t.name;
            if (t.parent != null && (n.StartsWith("__") || n == "Collider")) n = t.parent.name + "/" + n;
            return n;
        }

        public static string Report(List<Spot> spots)
        {
            var sb = new StringBuilder();
            // merge neighbours so one bad corner is one line
            var used = new bool[spots.Count];
            for (int i = 0; i < spots.Count; i++)
            {
                if (used[i]) continue;
                int count = 1;
                for (int j = i + 1; j < spots.Count; j++)
                    if (!used[j] && spots[j].kind == spots[i].kind && (spots[j].pos - spots[i].pos).sqrMagnitude < 4f) { used[j] = true; count++; }
                sb.AppendLine($"{spots[i].kind} {spots[i].pos.ToString("F1")} x{count} : {spots[i].under}");
            }
            return $"{spots.Count} spots\n" + sb;
        }
    }
}
