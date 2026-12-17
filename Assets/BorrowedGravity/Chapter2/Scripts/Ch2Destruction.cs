using System.Collections;
using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>Damageable scenery and individual liquid volumes for the station's merged lab mesh.</summary>
    public sealed class Ch2Destruction : MonoBehaviour
    {
        int hitsLeft;
        Transform liquid;
        Material fluidMaterial;
        Mesh labMesh;

        public static void Prepare()
        {
            var cover = GameObject.Find("Cover (generated)");
            if (cover != null)
                foreach (Transform prop in cover.transform)
                {
                    int hits = prop.name switch { "CoverCell" => 1, "CoverRack" => 3, "CoverPanel" => 4, _ => 7 };
                    MakeBreakable(prop.gameObject, hits);
                }

            foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                string name = renderer.name;
                if (name.StartsWith("KitPlant_") || name.StartsWith("medit_box") || name.StartsWith("hospital-bed"))
                    MakeBreakable(renderer.gameObject, name.Contains("Tree") ? 5 : 3);
                if (name == "Z4_Lab_Props") PrepareTanks(renderer);
                if (name.StartsWith("KitPlant_") || name == "Z3_Garden_Props" || name == "Z2_Kitchen_Props")
                {
                    // Generated hulls use the merged model's pivot. Scale around each piece's own centre.
                    foreach (var c in renderer.GetComponentsInChildren<Collider>())
                    {
                        if (!c.enabled || c.name != "__SolidCollider") continue;
                        var bounds = c.bounds;
                        if (bounds.size.y < 0.25f || bounds.size.magnitude > 7f) continue;
                        float factor = name.StartsWith("KitPlant_") ? 0.80f : 0.92f;
                        c.transform.localScale *= factor;
                        c.transform.position += (bounds.center - c.transform.position) * (1f - factor);
                    }
                }
            }

            // Baked panes can have a second solid copy on their original merged prop.
            foreach (var pane in FindObjectsByType<Ch2Glass>(FindObjectsSortMode.None))
            {
                var bounds = pane.GetComponent<Renderer>().bounds;
                foreach (var other in Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (other.name != "__SolidCollider" || other.transform.IsChildOf(pane.transform)) continue;
                    if ((other.bounds.center - bounds.center).sqrMagnitude < 0.001f &&
                        (other.bounds.size - bounds.size).sqrMagnitude < 0.005f) other.enabled = false;
                }
            }
        }

        static void MakeBreakable(GameObject prop, int hits)
        {
            if (prop.TryGetComponent<Ch2Destruction>(out _)) return;
            prop.AddComponent<Ch2Destruction>().hitsLeft = hits;
            foreach (var box in prop.GetComponentsInChildren<BoxCollider>())
                if (!box.isTrigger && box.name != "__SolidCollider") box.size *= 0.95f;
        }

        static void PrepareTanks(MeshRenderer lab)
        {
            var materials = lab.sharedMaterials;
            int slot = System.Array.FindIndex(materials, m => m != null && m.name.StartsWith("M_Z4_Liquid"));
            if (slot < 0) return;
            var solids = lab.GetComponentsInChildren<Collider>();
            var volumes = new System.Collections.Generic.List<Bounds>();
            foreach (var pane in FindObjectsByType<Ch2Glass>(FindObjectsSortMode.None))
            {
                var b = pane.GetComponent<Renderer>().bounds;
                // Both the workbench vials and floor tanks have a concentric, shorter liquid hull.
                if (!lab.bounds.Contains(b.center) || b.size.y < 0.29f || b.size.x < 0.26f) continue;
                foreach (var c in solids)
                {
                    if (!c.enabled || c.name != "__SolidCollider") continue;
                    var volume = c.bounds;
                    var offset = volume.center - b.center;
                    if (!b.Contains(volume.center) || Mathf.Abs(offset.x) > 0.02f || Mathf.Abs(offset.z) > 0.02f ||
                        volume.size.y < b.size.y * 0.5f || volume.size.y > b.size.y * 0.8f ||
                        volume.size.x >= b.size.x || volume.size.z >= b.size.z) continue;
                    volumes.Add(volume);
                    c.enabled = false;
                    var tank = pane.gameObject.AddComponent<Ch2Destruction>();
                    tank.fluidMaterial = new Material(materials[slot]) { name = "Coolant" };
                    tank.fluidMaterial.SetColor("_EmissionColor", b.size.x < 1f
                        ? new Color(0.52f, 0.12f, 0.38f) : new Color(0.04f, 0.38f, 0.34f));
                    tank.fluidMaterial.SetColor("_BaseColor", b.size.x < 1f
                        ? new Color(0.85f, 0.32f, 0.66f) : new Color(0.04f, 0.53f, 0.47f));
                    tank.liquid = tank.MakeFluid("Tank liquid", volume.center, volume.size);
                    break;
                }
            }
            if (volumes.Count == 0) return;
            // Pink vial contents share the neon submesh with the room lights. Only remove
            // triangles inside the replaced fluid hulls, leaving the asset and lights intact.
            var filter = lab.GetComponent<MeshFilter>();
            var mesh = filter.mesh;
            lab.gameObject.AddComponent<Ch2Destruction>().labMesh = mesh;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = lab.transform.TransformPoint(vertices[i]);
            for (int i = 0; i < materials.Length; i++)
            {
                if (i != slot && (materials[i] == null || !materials[i].name.Contains("Neon"))) continue;
                var indices = mesh.GetTriangles(i);
                var keep = new System.Collections.Generic.List<int>(indices.Length);
                for (int j = 0; j < indices.Length; j += 3)
                {
                    var center = (vertices[indices[j]] + vertices[indices[j+1]] + vertices[indices[j+2]]) / 3f;
                    bool fluid = false;
                    foreach (var volume in volumes)
                        if (volume.SqrDistance(center) < 0.000001f) { fluid = true; break; }
                    if (fluid) continue;
                    keep.Add(indices[j]);
                    keep.Add(indices[j+1]);
                    keep.Add(indices[j+2]);
                }
                mesh.SetTriangles(keep, i, false);
            }
        }

        Transform MakeFluid(string label, Vector3 position, Vector3 size)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            obj.name = label;
            obj.GetComponent<Collider>().enabled = false;
            obj.GetComponent<Renderer>().sharedMaterial = fluidMaterial;
            obj.transform.position = position;
            obj.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.z);
            obj.transform.SetParent(transform, true);
            return obj.transform;
        }

        public static bool Hit(RaycastHit hit, Vector3 direction)
        {
            var glass = hit.collider.GetComponentInParent<Ch2Glass>();
            if (glass != null)
            {
                glass.Break(hit.point, direction);
                return true;
            }
            var prop = hit.collider.GetComponentInParent<Ch2Destruction>();
            if (prop == null || prop.hitsLeft <= 0) return false;
            int remaining = --prop.hitsLeft;
            var hot = new Color(1f, 0.42f, 0.09f);
            var contact = hit.point + hit.normal * 0.045f;
            if (remaining > 0)
            {
                Ch2Fx.Impact(hit.point, hit.normal, hot, true, remaining == 1 ? 1.45f : 0.9f);
                if (remaining <= 2) Ch2Fx.Smoke(contact, remaining == 1 ? 0.65f : 0.38f);
                Ch2Audio.PlayAt(Ch2Sound.ImpactWall, hit.point, remaining == 1 ? 0.8f : 0.5f, 30f);
                return true;
            }
            var parts = prop.GetComponentsInChildren<MeshRenderer>();
            Ch2Shatter.Break(parts, hit.point, 4f);
            if (prop.name == "CoverCell") Ch2Fx.Explosion(hit.point, 0.6f);
            else
            {
                float size = Mathf.Clamp(hit.collider.bounds.size.magnitude * 0.32f, 0.45f, 1.2f);
                Ch2Fx.Burst(contact, size, hot);
                Ch2Fx.Impact(contact, hit.normal, hot, true, 1.7f * size);
            }
            Ch2Audio.PlayAt(Ch2Sound.Explosion, hit.point, 0.55f, 25f);
            prop.gameObject.SetActive(false);
            return true;
        }

        public void Spill(Vector3 impact)
        {
            if (liquid != null) StartCoroutine(Drain(impact));
        }

        IEnumerator Drain(Vector3 impact)
        {
            var bounds = liquid.GetComponent<Renderer>().bounds;
            var outward = Vector3.ProjectOnPlane(impact - bounds.center, Vector3.up).normalized;
            if (outward.sqrMagnitude < 0.1f) outward = Vector3.back;
            float radius = bounds.extents.x;
            bool vial = radius < 0.5f;
            var bottom = bounds.center - Vector3.up * bounds.extents.y;
            var lip = bottom + outward * (radius * 0.88f);
            var floor = bottom + outward * (vial ? 0.39f : radius + 0.91f);
            if (Physics.Raycast(floor + Vector3.up * 0.04f, Vector3.down, out var ground, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                // The bench collision box ends below its decorative top. The vial base
                // is flush with the visible surface, unless the stream misses the bench.
                floor.y = vial && Mathf.Abs(ground.point.y - bottom.y) < 0.12f ? bottom.y : ground.point.y;
            else floor.y = 0f;
            float fall = Mathf.Sqrt(2f * Mathf.Max(0.02f, bounds.max.y - floor.y) / 9.81f);
            float duration = vial ? 1.25f : 2.4f;
            float thickness = vial ? 0.004f : 0.014f;
            var pool = MakeFluid("Coolant pool", floor + Vector3.up * thickness, Vector3.zero);
            var stream = new GameObject("Coolant spill").AddComponent<LineRenderer>();
            stream.transform.SetParent(transform, false);
            stream.sharedMaterial = fluidMaterial;
            stream.positionCount = 12;
            stream.numCapVertices = 4;
            stream.useWorldSpace = true;
            var drops = new Transform[14];
            for (int i = 0; i < drops.Length; i++)
                drops[i] = MakeFluid("Splash", floor, Vector3.zero);
            var full = liquid.localScale;
            bool landed = false;
            // Sample the level when each section left the glass, including the trailing end.
            for (float time = 0f; time < duration + fall; time += Time.deltaTime)
            {
                float left = Mathf.Clamp01(1f - time / duration);
                liquid.localScale = new Vector3(full.x, full.y * left, full.z);
                liquid.position = bottom + Vector3.up * (bounds.extents.y * left);
                float head = Mathf.Clamp01(time / fall);
                if (!landed && time >= fall)
                {
                    landed = true;
                    Ch2Audio.PlayAt(vial ? Ch2Sound.Splash : Ch2Sound.Pour, floor, vial ? 0.56f : 0.86f, vial ? 12f : 24f);
                }
                float tail = Mathf.Clamp01((time - duration) / fall);
                float arrived = Mathf.Clamp01((time - fall) / duration);
                stream.widthMultiplier = radius * 0.77f * Mathf.Sqrt(1f - arrived);
                for (int i = 0; i < stream.positionCount; i++)
                {
                    float t = Mathf.Lerp(tail, head, i / (stream.positionCount - 1f));
                    float level = Mathf.Clamp01(1f - (time - t * fall) / duration);
                    var source = lip + Vector3.up * (bounds.size.y * level);
                    var point = Vector3.Lerp(source, floor, t);
                    point.y = Mathf.Lerp(source.y, floor.y, t * t);
                    stream.SetPosition(i, point);
                }
                for (int i = 0; i < drops.Length; i++)
                {
                    float t = Mathf.Repeat((time - fall) * 2.4f + i * 0.37f, 1f);
                    var side = Quaternion.Euler(0f, i * 137.5f, 0f) * outward;
                    drops[i].position = floor + radius * (side * t + Vector3.up * (2f * t * (1f - t)));
                    drops[i].localScale = Vector3.one * (head < 1f ? 0f : radius * 0.11f * (1f - t) * Mathf.Sqrt(1f - arrived));
                }
                float spread = radius * Mathf.Sqrt(arrived);
                pool.localScale = new Vector3(3.6f * spread, thickness, 3f * spread);
                yield return null;
            }
            pool.localScale = new Vector3(3.6f * radius, thickness, 3f * radius);
            Destroy(liquid.gameObject);
            Destroy(stream.gameObject);
            foreach (var drop in drops) Destroy(drop.gameObject);
        }

        void OnDestroy()
        {
            if (labMesh != null) Destroy(labMesh);
            if (fluidMaterial != null) Destroy(fluidMaterial);
        }
    }
}
