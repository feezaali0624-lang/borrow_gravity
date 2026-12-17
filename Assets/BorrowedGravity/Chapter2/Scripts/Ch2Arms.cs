using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// First-person astronaut arms that hold the AUG: suit sleeves with an amber cuff and dark gloves,
    /// right hand on the pistol grip, left hand under the handguard. Built as low-poly meshes at runtime to
    /// match the station's art, and parented to the viewmodel so sway, recoil and reload move them with the gun.
    /// Positions are in the viewmodel's space (z = barrel forward, y = up).
    /// </summary>
    public class Ch2Arms : MonoBehaviour
    {
        // Measured on the AUG in viewmodel space: pistol grip runs from (z -0.02, y 0) down-back to (z -0.045, y -0.075);
        // the handguard's underside sits at y ~0.02 between z 0.08 and 0.28.
        public Vector3 rightElbow = new Vector3(0.13f, -0.27f, -0.4f);
        public Vector3 leftElbow = new Vector3(-0.2f, -0.2f, -0.02f);
        [Tooltip("Where the gun sits in front of the camera once it has hands on it.")]
        public Vector3 holdPosition = new Vector3(0.13f, -0.145f, 0.4f);

        Material suit, glove, plate, cuff;

        void Awake()
        {
            var gun = GetComponent<Ch2LaserGun>();
            if (gun != null) gun.hipPosition = holdPosition;
            Build();
            // soft fill so the hands and rifle never go black in the dark halls (short range: walls barely notice)
            if (transform.parent != null)
            {
                var fill = new GameObject("Viewmodel fill").AddComponent<Light>();
                fill.transform.SetParent(transform, false);
                fill.transform.localPosition = new Vector3(-0.05f, 0.15f, 0.05f) - holdPosition;
                fill.type = LightType.Point;
                fill.range = 1.2f;
                fill.intensity = 0.6f;
                fill.color = new Color(0.85f, 0.9f, 1f);
                fill.shadows = LightShadows.None;
            }
        }

        public void Build()
        {
            var old = transform.Find("Arms");
            if (old != null) Destroy(old.gameObject);
            var root = new GameObject("Arms").transform;
            root.SetParent(transform, false);
            root.gameObject.layer = gameObject.layer;

            suit = Lit(new Color(0.8f, 0.82f, 0.85f), 0.35f, 0f);
            glove = Lit(new Color(0.6f, 0.63f, 0.68f), 0.35f, 0.05f);   // light suit gloves read against the black rifle
            plate = Lit(new Color(0.24f, 0.27f, 0.31f), 0.5f, 0.3f);
            cuff = Lit(new Color(0.93f, 0.55f, 0.2f), 0.4f, 0f);

            // ---- right hand: a fist wrapped round the pistol grip, index finger along the trigger guard ----
            var r = Part(root, "Right glove", new Vector3(0f, -0.038f, -0.032f), Quaternion.Euler(-18f, 0f, 0f)); // grip axis leans back
            Box(r, new Vector3(0.031f, 0f, -0.006f), new Vector3(0.024f, 0.082f, 0.07f), glove);    // back of the hand (outside)
            Box(r, new Vector3(0.044f, 0.004f, -0.004f), new Vector3(0.006f, 0.05f, 0.045f), plate); // armour plate on the back
            Box(r, new Vector3(0.002f, -0.006f, 0.026f), new Vector3(0.068f, 0.07f, 0.022f), glove); // fingers curled round the front
            Box(r, new Vector3(0.002f, 0.022f, 0.032f), new Vector3(0.07f, 0.012f, 0.012f), plate);  // knuckle ridge
            Box(r, new Vector3(-0.03f, -0.006f, 0.004f), new Vector3(0.016f, 0.064f, 0.05f), glove); // fingertips on the far side
            Box(r, new Vector3(-0.02f, 0.042f, -0.004f), new Vector3(0.02f, 0.02f, 0.06f), glove)    // thumb over the top
                .localRotation = Quaternion.Euler(0f, 10f, 0f);
            Box(r, new Vector3(0.028f, 0.045f, 0.045f), new Vector3(0.016f, 0.016f, 0.055f), glove)  // trigger finger on the guard
                .localRotation = Quaternion.Euler(10f, 0f, 0f);
            Vector3 rWrist = new Vector3(0.036f, -0.075f, -0.095f);
            Box(root, rWrist + new Vector3(-0.004f, 0.012f, 0.03f), new Vector3(0.05f, 0.05f, 0.05f), glove); // heel of the hand
            Sleeve(root, rightElbow, rWrist, 0.062f, 0.046f);
            Ring(root, rWrist + (rightElbow - rWrist).normalized * 0.035f, rWrist + (rightElbow - rWrist).normalized * 0.005f, 0.05f);

            // ---- left hand: wrapped round the handguard from the left (the side you see): heel and thumb on the
            // near side, fingers under and up the far side ----
            var l = Part(root, "Left glove", new Vector3(-0.004f, 0.012f, 0.15f), Quaternion.Euler(0f, -6f, 0f));
            l.localScale = Vector3.one * 1.2f;
            Box(l, new Vector3(-0.034f, -0.004f, 0f), new Vector3(0.022f, 0.056f, 0.085f), glove);    // palm against the near side
            Box(l, new Vector3(-0.044f, 0.002f, 0.004f), new Vector3(0.005f, 0.036f, 0.055f), plate); // back-of-hand plate
            Box(l, new Vector3(-0.024f, 0.036f, 0.02f), new Vector3(0.02f, 0.018f, 0.068f), glove)     // thumb along the top edge
                .localRotation = Quaternion.Euler(0f, 8f, 0f);
            Box(l, new Vector3(0.002f, -0.036f, 0f), new Vector3(0.07f, 0.02f, 0.08f), glove);         // fingers under the guard
            Box(l, new Vector3(0.034f, -0.012f, 0.002f), new Vector3(0.016f, 0.05f, 0.072f), glove);   // fingertips up the far side
            Box(l, new Vector3(-0.028f, -0.034f, -0.046f), new Vector3(0.05f, 0.04f, 0.05f), glove);   // heel of the hand
            Vector3 lWrist = new Vector3(-0.035f, -0.045f, 0.085f);
            Sleeve(root, leftElbow, lWrist, 0.068f, 0.05f);
            Ring(root, lWrist + (leftElbow - lWrist).normalized * 0.035f, lWrist + (leftElbow - lWrist).normalized * 0.005f, 0.05f);

            foreach (var rend in root.GetComponentsInChildren<Renderer>())
            {
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.gameObject.layer = gameObject.layer;
            }
        }

        static Material Lit(Color c, float smooth, float metal)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        static Transform Part(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = rot;
            return t;
        }

        static Transform Box(Transform parent, Vector3 pos, Vector3 size, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(b.GetComponent<Collider>());
            b.transform.SetParent(parent, false);
            b.transform.localPosition = pos;
            b.transform.localScale = size;
            b.GetComponent<MeshRenderer>().sharedMaterial = m;
            return b.transform;
        }

        void Sleeve(Transform parent, Vector3 from, Vector3 to, float r0, float r1)
        {
            var go = new GameObject("Sleeve");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Tube(from, to, r0, r1, 8, true);
            go.AddComponent<MeshRenderer>().sharedMaterial = suit;
        }

        void Ring(Transform parent, Vector3 from, Vector3 to, float r)
        {
            var go = new GameObject("Cuff");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Tube(from, to, r, r, 8, false);
            go.AddComponent<MeshRenderer>().sharedMaterial = cuff;
        }

        /// <summary>Flat-shaded tapered prism between two points (low-poly look), with a slight bulge mid-way.</summary>
        static Mesh Tube(Vector3 a, Vector3 b, float ra, float rb, int sides, bool bulge)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(axis, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, axis);
            int rings = bulge ? 3 : 2;
            var ringPts = new Vector3[rings][];
            for (int k = 0; k < rings; k++)
            {
                float t = k / (float)(rings - 1);
                float r = Mathf.Lerp(ra, rb, t) * (bulge && k == 1 ? 1.12f : 1f);
                Vector3 c = Vector3.Lerp(a, b, t);
                ringPts[k] = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float ang = (i + 0.5f) / sides * Mathf.PI * 2f;
                    ringPts[k][i] = c + (side * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * r;
                }
            }
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            for (int k = 0; k < rings - 1; k++)
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    int v = verts.Count;
                    verts.Add(ringPts[k][i]); verts.Add(ringPts[k][j]); verts.Add(ringPts[k + 1][j]); verts.Add(ringPts[k + 1][i]);
                    tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
                }
            // end cap at b
            int cv = verts.Count;
            verts.Add(b);
            for (int i = 0; i < sides; i++) verts.Add(ringPts[rings - 1][i]);
            for (int i = 0; i < sides; i++) tris.AddRange(new[] { cv, cv + 1 + i, cv + 1 + (i + 1) % sides });
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
