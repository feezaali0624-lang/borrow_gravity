using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BorrowGravity.Chapter2.EditorTools
{
    /// <summary>
    /// Builds the Chapter 2 space station scene from the Blender export:
    /// station models (Env/*.fbx) + colliders + URP materials, the rigged astronaut as a playable character
    /// (Chapter 1 PlayerController, so walking/jumping/gravity zones work the same), a follow camera, lights,
    /// checkpoints and a kill volume. Chapter 1 scenes are not touched.
    /// Menu: BorrowGravity / Chapter 2 / Build Station Scene
    /// </summary>
    public static class Chapter2Builder
    {
        const string Root = Ch2ImportPostprocessor.Root;
        const string EnvDir = Root + "/Env";
        const string MatDir = Root + "/Materials";
        const string CharacterPath = Root + "/Character/Astronaut.fbx";
        public const string ScenePath = "Assets/Scenes/Chapter2/Chapter2_Stage2.unity";

        [MenuItem("BorrowGravity/Chapter 2/Build Station Scene", priority = 100)]
        public static void Build()
        {
            var envModels = Directory.Exists(EnvDir)
                ? Directory.GetFiles(EnvDir, "*.fbx", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToList()
                : new List<string>();
            if (envModels.Count == 0)
            {
                EditorUtility.DisplayDialog("Chapter 2", $"No station FBX found in {EnvDir}. Export the station from Blender first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------- station ----------
            var station = new GameObject("Station").transform;
            foreach (var path in envModels)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                inst.transform.SetParent(station, false);
            }
            OrientRouteAlongPlusX(station);
            int matCount = ConvertMaterials(station);
            int colCount = AddColliders(station);

            // ---------- gameplay ----------
            var start = Ch2Marker.FindAll("player_start").OrderBy(m => m.GetInt("player", 1)).FirstOrDefault();
            Vector3 spawn = start != null ? start.transform.position : Vector3.zero;
            var player = BuildPlayer(spawn + Vector3.up * 1.0f);
            var cam = BuildCamera(player);
            BuildSystems(player);
            int cps = BuildCheckpoints();
            int enemies = BuildEnemies();
            BuildLights();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = player.gameObject;
            Debug.Log($"[Chapter2] Built {ScenePath}: {envModels.Count} station files, {colCount} colliders, {matCount} materials, {cps} checkpoints, {enemies} enemies. First person: mouse to look, WASD to move, Space jump, Left Mouse / F fire, R reload.");
        }

        // The Blender layout runs along +X (rocket → Control Room). Unity's FBX axis conversion can flip it; turn it back.
        static void OrientRouteAlongPlusX(Transform station)
        {
            var start = Ch2Marker.FindAll("player_start").FirstOrDefault();
            var end = Ch2Marker.FindAll("missile_locker", 6).FirstOrDefault();
            if (start == null || end == null) return;
            if (end.transform.position.x < start.transform.position.x)
                station.rotation = Quaternion.Euler(0f, 180f, 0f) * station.rotation;
        }

        // ---------- materials: flat low-poly colours, glowing neon, see-through glass ----------

        static readonly string[] GlowKeys = { "Neon", "Screen", "Glow", "Spark", "Liquid", "Keypad", "Locker_Red", "PoisonVine", "Planet" };
        static readonly string[] GlassKeys = { "Glass", "Hologram" };

        static int ConvertMaterials(Transform station)
        {
            Directory.CreateDirectory(MatDir);
            var cache = new Dictionary<string, Material>();
            foreach (var r in station.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string name = Clean(src.name);
                    if (!cache.TryGetValue(name, out var m)) cache[name] = m = MakeMaterial(name, BaseColor(src));
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = IsGlow(r.sharedMaterial ? r.sharedMaterial.name : "") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            AssetDatabase.SaveAssets();
            return cache.Count;
        }

        static string Clean(string n) => n.Replace(" (Instance)", "").Replace(".", "_").Trim();
        static bool IsGlow(string n) => GlowKeys.Any(k => n.Contains(k));
        static bool IsGlass(string n) => GlassKeys.Any(k => n.Contains(k));

        static Color BaseColor(Material src)
        {
            if (src.HasProperty("_BaseColor")) return src.GetColor("_BaseColor");
            if (src.HasProperty("_Color")) return src.GetColor("_Color");
            return Color.gray;
        }

        static Material MakeMaterial(string name, Color c)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            c.a = 1f;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", name.Contains("Steel") || name.Contains("Locker_Gold") ? 0.65f : 0.25f);
            m.SetFloat("_Metallic", name.Contains("Steel") || name.Contains("Gold") ? 0.6f : 0f);
            if (IsGlow(name))
            {
                float strength = name.Contains("Planet") ? 0.6f : name.Contains("Screen") ? 1.2f : 2.5f;
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.SetColor("_EmissionColor", c * strength);
            }
            else if (name.Contains("Enemy") || name.Contains("Rust"))
            {
                m.EnableKeyword("_EMISSION"); // enemies flash when hit (Ch2Enemy drives _EmissionColor)
                m.SetColor("_EmissionColor", Color.black);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            if (IsGlass(name))
            {
                c.a = name.Contains("Hologram") ? 0.45f : 0.18f;
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------- colliders ----------

        static readonly string[] NoColliderKeys = { "hologram", "Hologram", "Backdrop", "DomeGlass", "Text", "Warning", "Under_Attack" };

        static int AddColliders(Transform station)
        {
            int n = 0;
            foreach (var mf in station.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var go = mf.gameObject;
                if (NoColliderKeys.Any(k => go.name.Contains(k))) continue;
                if (go.GetComponent<Collider>() != null) continue;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                n++;
            }
            return n;
        }

        // ---------- player: the rigged astronaut on the Chapter 1 controller ----------

        static PlayerController BuildPlayer(Vector3 pos)
        {
            var root = new GameObject("Player_A");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.LookRotation(Vector3.right);
            var col = root.AddComponent<CapsuleCollider>();
            col.height = 1.8f;
            col.radius = 0.4f;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1f;
            var g = root.AddComponent<GravityAffected>();
            g.gravityScale = 2f;
            g.zeroGResponse = ZeroGravityResponse.Reduced;
            g.reducedGravityFactor = 0.6f;
            g.isPlayer = true;
            var pc = root.AddComponent<PlayerController>();
            pc.playerIndex = 0;
            pc.displayName = "A";
            pc.color = new Color(1f, 0.55f, 0.15f);
            pc.keys = new PlayerKeys { up = Key.W, down = Key.S, left = Key.A, right = Key.D, jump = Key.Space, power = Key.E };
            // indoors: a lower jump than Chapter 1's open-space platforming (10)
            pc.jumpVelocity = 7f;
            pc.airJumpScale = 0.75f;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[Chapter2] Astronaut not found at {CharacterPath}; using a capsule.");
                var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.DestroyImmediate(cap.GetComponent<Collider>());
                cap.transform.SetParent(root.transform, false);
                return pc;
            }
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            model.name = "AstronautModel";
            model.transform.SetParent(root.transform, false);
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            var anim = model.GetComponent<Animator>();
            if (anim != null) anim.enabled = false; // posed by Ch2AstronautWalk, no clips
            FitModel(model.transform, root.transform, 1.8f);
            model.AddComponent<Ch2AstronautWalk>();
            return pc;
        }

        /// <summary>Scale the model to the capsule height, face it along the player's forward and put its feet at the capsule bottom.</summary>
        static void FitModel(Transform model, Transform root, float height)
        {
            var rends = model.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;

            // facing: the right side of the body is where the "Right arm" bone is
            Transform l = FindDeep(model, "Left arm"), r = FindDeep(model, "Right arm");
            if (l != null && r != null)
            {
                Vector3 bodyRight = Vector3.ProjectOnPlane(r.position - l.position, root.up).normalized;
                Vector3 bodyFwd = Vector3.Cross(bodyRight, root.up);
                if (bodyFwd.sqrMagnitude > 0.01f)
                    model.rotation = Quaternion.FromToRotation(bodyFwd, root.forward) * model.rotation;
            }

            Bounds b = GetBounds(rends);
            if (b.size.y > 0.01f) model.localScale *= height / b.size.y;
            b = GetBounds(rends);
            float feet = root.position.y - height * 0.5f;
            model.position += new Vector3(root.position.x - b.center.x, feet - b.min.y, root.position.z - b.center.z);
        }

        static Bounds GetBounds(Renderer[] rends)
        {
            var b = rends[0].bounds;
            foreach (var x in rends) b.Encapsulate(x.bounds);
            return b;
        }

        static Transform FindDeep(Transform t, string name)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
                if (string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        const string GunPath = Root + "/Weapons/AUG.fbx";

        /// <summary>First-person camera (Chapter 2 is FPP only) with the AUG laser rifle as the viewmodel.</summary>
        static Camera BuildCamera(PlayerController p)
        {
            var camGo = new GameObject("Camera_A") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 3000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.backgroundColor = new Color(0.01f, 0.012f, 0.03f);
            camGo.AddComponent<AudioListener>();
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camGo.transform.SetPositionAndRotation(p.transform.position + Vector3.up * 0.72f, p.transform.rotation);
            var fp = camGo.AddComponent<Ch2FirstPersonCamera>();
            fp.player = p;
            p.ViewCamera = cam;
            var link = p.gameObject.AddComponent<PlayerCameraLink>();
            link.view = cam;

            // viewmodel: the AUG held low on the right, barrel along the camera's forward
            var vm = new GameObject("Viewmodel_AUG");
            vm.transform.SetParent(camGo.transform, false);
            var gun = vm.AddComponent<Ch2LaserGun>();
            gun.view = cam;
            vm.transform.localPosition = gun.hipPosition;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GunPath);
            if (prefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                model.name = "AUG";
                model.transform.SetParent(vm.transform, false);
                model.transform.localScale *= 0.8f; // a touch smaller on screen than life size
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                var rends = model.GetComponentsInChildren<Renderer>(true);
                // gun materials: flat low-poly colours
                foreach (var r in rends)
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] != null) mats[i] = MakeMaterial(Clean(mats[i].name), BaseColor(mats[i]));
                    r.sharedMaterials = mats;
                }
                // make the long axis the barrel (+Z); muzzle at the far end
                Bounds b = GetBounds(rends);
                Vector3 local = vm.transform.InverseTransformVector(b.size);
                local = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
                if (local.x > local.z && local.x > local.y) model.transform.localRotation = Quaternion.Euler(0f, -90f, 0f) * model.transform.localRotation;
                // muzzle end is the thin end: compare the gun's height near each end, turn it round if needed
                float thinFront = EndHeight(model.transform, vm.transform, true), thinBack = EndHeight(model.transform, vm.transform, false);
                if (thinBack < thinFront) model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * model.transform.localRotation;
                b = GetBounds(rends);
                Vector3 c0 = vm.transform.InverseTransformPoint(b.center);
                model.transform.localPosition -= c0; // centre the gun on the viewmodel pivot
                b = GetBounds(rends);
                var muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(vm.transform, false);
                muzzle.localPosition = new Vector3(0f, 0.03f, Mathf.Abs(vm.transform.InverseTransformVector(b.size).z) * 0.5f);
                gun.model = model.transform;
                gun.muzzle = muzzle;
            }
            else Debug.LogWarning($"[Chapter2] Gun not found at {GunPath}");
            return cam;
        }

        /// <summary>Vertical size of the gun within the last 12% of its length at the front (+Z) or back (-Z), in viewmodel space.</summary>
        static float EndHeight(Transform model, Transform space, bool front)
        {
            var pts = new System.Collections.Generic.List<Vector3>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null)
                    foreach (var v in mf.sharedMesh.vertices) pts.Add(space.InverseTransformPoint(mf.transform.TransformPoint(v)));
            if (pts.Count == 0) return 0f;
            float minZ = pts.Min(p => p.z), maxZ = pts.Max(p => p.z), len = maxZ - minZ;
            var end = pts.Where(p => front ? p.z > maxZ - len * 0.12f : p.z < minZ + len * 0.12f).ToList();
            return end.Count == 0 ? 0f : end.Max(p => p.y) - end.Min(p => p.y);
        }

        /// <summary>Contestants, drones and bosses exported from Blender become shootable.</summary>
        static int BuildEnemies()
        {
            int n = 0;
            foreach (var m in Object.FindObjectsByType<Ch2Marker>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string t = m.Type;
                if (t != "contestant" && t != "boss_model" && t != "drone") continue;
                var e = m.gameObject.GetComponent<Ch2Enemy>() ?? m.gameObject.AddComponent<Ch2Enemy>();
                e.maxHealth = t == "boss_model" ? 400f : t == "drone" ? 50f : 75f;
                n++;
            }
            return n;
        }

        static void BuildSystems(PlayerController player)
        {
            var sys = new GameObject("GameSystems");
            sys.AddComponent<Ch2SoloMode>(); // single-player: one astronaut, full-screen HUD and controls
            // Chapter 1 stage systems: StageManager (pause on Esc/P, C = camera view, hold R = checkpoint),
            // GameUI (HUD + camera/pause buttons) and VirtualControls (mouse look, phone joystick and drag-to-look)
            var sm = sys.AddComponent<StageManager>();
            sm.stageNumber = 1;
            sm.stageTitle = "CHAPTER 2 — STAGE 2: THE STATION";
            sm.objectiveText = "Explore the station";
            sm.introText = "";
            sm.completeTitle = "STAGE COMPLETE";
            var ui = sys.AddComponent<GameUI>();
            ui.icons = AssetDatabase.LoadAssetAtPath<HudIcons>("Assets/Art/BorrowedGravity/HudIcons.asset");
            ui.playerA = player;
            sys.AddComponent<VirtualControls>().icons = ui.icons;
            var kill = sys.AddComponent<KillVolume>();
            var killMarker = Ch2Marker.FindAll("kill_volume").FirstOrDefault();
            kill.killY = killMarker != null ? killMarker.transform.position.y + 5f : -20f;
        }

        /// <summary>Chapter 1 Checkpoint triggers on every checkpoint marker (respawn after a fall into space).</summary>
        static int BuildCheckpoints()
        {
            var list = Ch2Marker.FindAll("checkpoint").OrderBy(m => m.transform.position.x).ToList();
            int section = 0;
            foreach (var m in list)
            {
                var box = m.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(6f, 4f, 6f);
                box.center = new Vector3(0f, 2f, 0f);
                var cp = m.gameObject.AddComponent<Checkpoint>();
                cp.section = ++section;
                cp.label = $"Level {m.Level} checkpoint";
                cp.isStart = m.Kind == "level_start" && m.Level == 1;
            }
            return list.Count;
        }

        const string SkyTexture = Root + "/Sky/Space_Nebula_6k.jpg";

        /// <summary>Space nebula panorama (2:1 equirectangular) as a Skybox/Panoramic material.</summary>
        static Material SkyMaterial()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyTexture);
            if (tex == null) { Debug.LogWarning($"[Chapter2] Sky texture missing at {SkyTexture}"); return null; }
            string path = MatDir + "/Sky_SpaceNebula.mat";
            Directory.CreateDirectory(MatDir);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Mapping", 1f);      // latitude-longitude layout
            m.SetFloat("_ImageType", 0f);    // 360 degrees
            m.SetFloat("_Exposure", 1f);
            m.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }

        static void BuildLights()
        {
            var lights = new GameObject("Lighting").transform;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(lights);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.85f, 0.72f);
            sun.intensity = 0.6f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.4f, 0.42f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.25f);
            RenderSettings.skybox = SkyMaterial();
            DynamicGI.UpdateEnvironment();

            // a soft light every few metres along the route so the interiors aren't flat-black (neon does the colour)
            var markers = Ch2Marker.FindAll("checkpoint").Concat(Ch2Marker.FindAll("contestant_spawn"));
            float minX = markers.Any() ? markers.Min(m => m.transform.position.x) : -40f;
            float maxX = markers.Any() ? markers.Max(m => m.transform.position.x) : 260f;
            for (float x = minX - 10f; x <= maxX + 10f; x += 9f)
            {
                var l = new GameObject($"RouteLight_{Mathf.RoundToInt(x)}").AddComponent<Light>();
                l.transform.SetParent(lights);
                l.type = LightType.Point;
                l.range = 16f;
                l.intensity = 6f;
                l.color = new Color(0.92f, 0.95f, 1f);
                l.shadows = LightShadows.None;
                l.transform.position = new Vector3(x, 3.2f, 0f);
            }

            var post = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Art/BorrowedGravity/Materials/BG_PostFX.asset");
            if (post != null)
            {
                var vol = new GameObject("Global Volume").AddComponent<Volume>();
                vol.transform.SetParent(lights);
                vol.isGlobal = true;
                vol.sharedProfile = post;
            }
        }
    }
}
