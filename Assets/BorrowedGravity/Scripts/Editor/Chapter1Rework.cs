using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorrowGravity.EditorTools
{
    /// <summary>
    /// Chapter 1 rework (Levels 001 and 002) applied to Game.unity: removes the hurdles the team cut, opens the
    /// Level 002 ending and adds the engine pickup, and makes the player's collisions solid.
    /// Safe to run more than once: every step looks its objects up and skips what is already done.
    /// </summary>
    public static class Chapter1Rework
    {
        const string ScenePath = "Assets/Scenes/Game.unity";

        [MenuItem("BorrowGravity/Chapter 1/Apply Level 001 + 002 Rework")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var log = new System.Text.StringBuilder();
            var s1 = Root(scene, "Level_Stage1");
            var s2 = Root(scene, "Level_Stage2");
            if (s1 != null) Level001(s1, log);
            if (s2 != null) Level002(s2, log);
            foreach (var r in new[] { s1, s2 }) if (r != null) SolidBodies(r, log);
            if (s1 != null) GravityLesson001(s1, log);
            if (s2 != null) GravityLesson002(s2, log);
            foreach (var r in new[] { s1, s2 }) if (r != null) HideZoneBoxes(r, log);
            EditorSceneManager.MarkSceneDirty(scene);
            return log.ToString();
        }

        // ---------------------------------------------------------------- Level 001

        static void Level001(Transform s, System.Text.StringBuilder log)
        {
            var env = s.Find("Environment");
            var play = s.Find("Gameplay");

            // 1. rocks: every loose floating rock / debris chunk (the far mesas and the bridge pillars stay)
            KillWhere(env.Find("5.2 Floating Debris Field"), n => n.StartsWith("Rock_Debris") || n.StartsWith("Debris_Plate") || n.StartsWith("Wreck_Hull"), log);
            KillWhere(env.Find("5.6 Falling Wreck"), n => n.StartsWith("Rock_Debris"), log);
            KillWhere(env.Find("Backdrop"), n => n.StartsWith("Rock_Debris") || n.StartsWith("Floating_Block"), log);
            KillWhere(play.Find("5.2 Debris"), n => n == "DebrisSweeper", log);
            KillWhere(play.Find("5.6 Wreck"), n => n.StartsWith("Rock_Debris"), log);

            SetHint(play, "Hint_5.2  Floating Debris Field", "Floating Debris Field", "A pulsing laser fence and a spinning rod. Watch the warning lights, time your dash, jump the rod.");

            // 2. rotating rod: a wider island under it (more room to land), and a longer, slower sweep
            var rodIsland = env.Find("5.2 Floating Debris Field/Island_M[0]");
            if (rodIsland != null && rodIsland.localScale.x < 1.3f)
            {
                rodIsland.localScale = new Vector3(1.45f, 1f, 1.45f);
                log.AppendLine("rod island widened");
            }

            // 3. pendulum (swinging cable) and the counterweight puzzle that only existed to pin it
            Kill(play.Find("5.3 Cable/SwingingCable"), log);
            Kill(play.Find("5.3 Cable/Counterweight"), log);
            Kill(play.Find("5.3 Cable/ClampSocket"), log);
            Kill(play.Find("5.3 Cable/ClampPad"), log);
            Kill(play.Find("Zones/Zone_Counterweight Field"), log);
            Kill(env.Find("5.3 The Cable Drop/Cable_Hanging[0]"), log);
            Kill(env.Find("5.3 The Cable Drop/Gravity_Arrow[0]"), log);
            SetHint(play, "Hint_5.3  The Cable Drop", "The Cable Drop", "Old cargo girders overhead. Keep moving to the bridge.");

            // 4. broken gap: keep the steps, drop the bridge floating above (and its zero-g field)
            Kill(play.Find("5.4 Bridge/LooseBridgeSection"), log);
            Kill(play.Find("Zones/Zone_Bridge Gap Field"), log);
            foreach (Transform t in Children(play.Find("5.4 Bridge")))
            {
                if (t.name != "WeakBracket") continue;
                foreach (var c in t.GetComponents<MonoBehaviour>())
                    if (c != null && (c.GetType().Name == "CrumblePlatform" || c.GetType().Name == "CrumbleOnLoad")) { Object.DestroyImmediate(c); log.AppendLine("bracket made solid"); }
                // a real step: wider and a little thicker so the landing reads clearly
                if (t.localScale.x < 1.5f) t.localScale = new Vector3(1.9f, t.localScale.y * 1.6f, t.localScale.z);
            }
            SetHint(play, "Hint_Broken Gap", "Broken Gap", "The bridge is gone. Hop down the two steps to reach the island.");

            // 5. gravity flip tower: gone. Its island becomes a second rotating rod
            Kill(play.Find("Zones/Zone_Flip Tower"), log);
            Kill(play.Find("5.5 Tower/TowerWall"), log);
            Kill(play.Find("5.5 Tower/TowerExit"), log);
            KillWhere(env.Find("5.5 Gravity Flip Tower"), n => n.StartsWith("Platform_Metal_2x2") || n.StartsWith("Gravity_Arrow") || n.StartsWith("GravityZone_Pad"), log);
            var tower = play.Find("5.5 Tower");
            var rod = play.Find("5.2 Debris/SweeperArm");
            if (tower != null && rod != null && tower.Find("SweeperArm") == null)
            {
                var copy = Object.Instantiate(rod.gameObject, tower);
                copy.name = "SweeperArm";
                copy.transform.position = new Vector3(109.6f, 0.6f, 0f); // clear of the checkpoint at x 103
                var rot = copy.GetComponent<Rotator>();
                if (rot != null) { rot.degreesPerSecond = -Mathf.Abs(rot.degreesPerSecond) * 1.15f; rot.section = 4; }
                // a longer arm on the big island
                var arm = copy.transform.Find("Arm"); var hit = copy.transform.Find("ArmHit");
                if (arm != null) arm.localScale = new Vector3(arm.localScale.x * 1.3f, arm.localScale.y, arm.localScale.z);
                if (hit != null) hit.localScale = new Vector3(hit.localScale.x * 1.3f, hit.localScale.y, hit.localScale.z);
                log.AppendLine("rotating rod placed on the old tower island");
            }
            // the tower used to drop you onto the next island from above: a short bridge spans that gap now
            var towerEnv = env.Find("5.5 Gravity Flip Tower");
            if (towerEnv != null && towerEnv.Find("RodBridge") == null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/BorrowedGravity/Prefabs/Stage1/Bridge_Section.prefab");
                if (prefab != null)
                {
                    var br = (GameObject)PrefabUtility.InstantiatePrefab(prefab, towerEnv);
                    br.name = "RodBridge";
                    br.transform.position = new Vector3(115.5f, -0.05f, 0f);
                    br.transform.localScale = new Vector3(1.05f, 1f, 1.6f);
                    log.AppendLine("bridge to the wreck island added");
                }
            }
            var cpTower = play.Find("Checkpoints/CheckpointTrigger_Gravity_Flip_Tower")?.GetComponent<Checkpoint>();
            if (cpTower != null) { cpTower.label = "Spinning Rod"; EditorUtility.SetDirty(cpTower); }
            SetHint(play, "Hint_5.5  Gravity Flip Tower", "Spinning Rod", "Another spinning rod, longer this time. Time your jump over it.");
        }

        // ---------------------------------------------------------------- Level 002

        static void Level002(Transform s, System.Text.StringBuilder log)
        {
            var env = s.Find("Environment");
            var play = s.Find("Gameplay");

            // 1. the flipping floor turns faster
            var flip = play.Find("6.1 Hall/FlipSlab");
            var fr = flip != null ? flip.GetComponent<Rotator>() : null;
            if (fr != null && fr.stepDuration > 0.9f)
            {
                fr.stepDuration = 0.75f; fr.stepInterval = Mathf.Max(3f, fr.stepInterval * 0.7f); fr.warnTime = Mathf.Min(fr.warnTime, 1.2f);
                fr.degreesPerSecond *= 1.5f;
                log.AppendLine("flip faster: interval " + fr.stepInterval + " duration " + fr.stepDuration);
            }

            // 2. box hurdle in the cargo lane: conveyor boxes, jammed container and its field
            Kill(play.Find("6.3 Lane/CargoConveyor"), log);
            KillWhere(play.Find("6.3 Lane"), n => n.StartsWith("Load") || n == "JammedContainer", log);
            Kill(play.Find("Zones/Zone_Lane Exit Field"), log);
            SetHint(play, "Hint_6.3  Magnetic Cargo Lane", "Cargo Lane", "The cargo lane is quiet now. Follow it to the airlock.");

            // 3. the boxes and rocks flying straight at you (debris storm)
            Kill(play.Find("6.7 Storm/DebrisStorm"), log);
            KillWhere(play.Find("6.7 Storm"), n => n.StartsWith("Projectile_") || n == "ShieldPanel" || n.StartsWith("Cover"), log);
            KillWhere(env.Find("6.7 Debris Storm"), n => n.StartsWith("Rock_Debris") || n.StartsWith("Debris_Plate"), log);
            SetHint(play, "Hint_6.7  Debris Storm", "Broken Hall", "The floor is broken. Jump the gaps to reach the vault.");

            // 4. the ending: no lockdown wall, and a real engine to grab before the exit opens
            var adv = play.Find("Adventure");
            KillWhere(adv, n => n == "LockdownBulkhead" || n == "PlateLedge" || n == "LedgeLeg" || n == "PlateLamp" || n == "LockdownPlate"
                                || n == "OverrideCrate" || n == "Zone_Vault Hall" || n == "Light", log);
            KillWhere(play.Find("Hints"), n => n == "Hint_Vault Lockdown", log);
            KillWhere(play.Find("Boards"), n => n.Contains("Vault Lockdown"), log);

            var vault = play.Find("6.8 Vault");
            var engineCore = env.Find("6.8 Engine Vault Door/Engine_Core[0]");
            if (vault != null && engineCore != null && vault.GetComponentInChildren<EnginePickup>() == null)
            {
                var pick = new GameObject("EnginePickup");
                pick.transform.SetParent(vault, false);
                pick.transform.position = new Vector3(136f, 5.2f, 3.2f);
                // the engine itself leaves its carrier and waits on the walkway, in the player's path
                engineCore.SetParent(pick.transform, true);
                engineCore.position = new Vector3(135.8f, 6.3f, 3.2f);
                var ep = pick.AddComponent<EnginePickup>();
                ep.visual = engineCore;
                ep.section = 7;
                var lgo = new GameObject("EngineGlow");
                lgo.transform.SetParent(pick.transform, false);
                lgo.transform.position = new Vector3(136f, 8.2f, 3.2f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point; l.range = 7f; l.intensity = 2.4f; l.color = new Color(1f, 0.72f, 0.38f);
                ep.glow = l;
                var goal = vault.Find("FinishGoal")?.GetComponent<GoalTrigger>();
                if (goal != null)
                {
                    goal.extraCondition = ep;
                    goal.waitingForCondition = "Grab the engine first! It's right here in the vault.";
                }
                log.AppendLine("engine pickup added");
            }
            SetHint(play, "Hint_6.8  Engine Vault", "Engine Vault", "There's the engine! Walk into it to take it, then step into the exit beacon.");
            var sm = s.GetComponentInChildren<StageManager>(true);
            if (sm != null) sm.objectiveText = "Find the Engine";
        }

        // ---------------------------------------------------------------- collisions

        /// <summary>
        /// Players slide along walls instead of pushing into them (the cause of walking into props), loose props
        /// use continuous collision, and decoration near the path that the player could walk into gets a collider.
        /// </summary>
        static void SolidBodies(Transform s, System.Text.StringBuilder log)
        {
            foreach (var p in s.GetComponentsInChildren<PlayerController>(true))
            {
                p.sweepWalls = true;
                p.stepHeight = 0.3f;
                EditorUtility.SetDirty(p);
            }
            int bodies = 0;
            foreach (var rb in s.GetComponentsInChildren<Rigidbody>(true))
            {
                if (rb.GetComponent<PlayerController>() != null || rb.isKinematic) continue;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                bodies++;
            }
            int added = 0;
            foreach (var mr in s.GetComponentsInChildren<MeshRenderer>(true))
            {
                var t = mr.transform;
                if (mr.GetComponent<Collider>() != null || mr.GetComponentInParent<Collider>(true) != null) continue;
                if (mr.GetComponentInParent<PlayerController>(true) != null || mr.GetComponent<TextMesh>() != null) continue;
                if (mr.GetComponentInParent<Rotator>(true) != null || mr.GetComponentInParent<EnginePart>(true) != null || mr.GetComponentInParent<EnginePickup>(true) != null) continue;
                string n = t.name;
                if (n.Contains("Arrow") || n.Contains("Beam") || n.Contains("Trim") || n.Contains("Stripe") || n.Contains("Marker") || n.Contains("Finish")
                    || n.Contains("Panel") || n.Contains("Edge") || n.Contains("Cable") || n.Contains("Lamp") || n.Contains("Pad") || n.Contains("Ring")
                    || n.Contains("Projectile") || n.Contains("Mesa") || n.Contains("Girder") || n.Contains("Wreck") || n.Contains("Spaceship")) continue;
                var b = mr.bounds;
                if (Mathf.Abs(b.center.z) > 12f || b.max.y < -0.5f || b.min.y > 22f) continue; // nothing below the play floor (pits stay pits)
                if (t.parent != null && (t.parent.name == "Backdrop" || t.parent.name.StartsWith("Zone_"))) continue;
                if (t.parent != null && t.parent.name == "6.5 Broken Wall Walk" && n.StartsWith("Station_Floor")) continue; // the pit under the wall walk stays a pit
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                t.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                added++;
            }
            log.AppendLine(s.name + ": players sweep walls, " + bodies + " loose bodies continuous, " + added + " props made solid");
        }

        // ---------------------------------------------------------------- helpers

        // ---------------------------------------------------------------- gravity lessons + clean zones

        const string BridgePrefab = "Assets/Art/BorrowedGravity/Prefabs/Stage1/Bridge_Section.prefab";

        /// <summary>The pink / blue wireframe boxes and chevrons: zones keep working, they just aren't drawn.</summary>
        static void HideZoneBoxes(Transform s, System.Text.StringBuilder log)
        {
            int n = 0;
            foreach (var z in s.GetComponentsInChildren<GravityZone>(true))
            {
                if (z.arrows != null) foreach (var a in z.arrows) if (a != null) { Object.DestroyImmediate(a.gameObject); n++; }
                z.arrows = new Transform[0];
                foreach (var c in Children(z.transform)) if (c.name.StartsWith("Arrow")) { Object.DestroyImmediate(c.gameObject); n++; }
                z.drawOutline = false;
                EditorUtility.SetDirty(z);
            }
            var all = new List<Transform>(s.GetComponentsInChildren<Transform>(true));
            foreach (var t in all) if (t != null && t.name.StartsWith("Gravity_Arrow")) { Object.DestroyImmediate(t.gameObject); n++; }
            if (n > 0) log.AppendLine(s.name + ": zone arrows removed " + n);
        }

        static void SetupZone(GravityZone z, Vector3 pos, Vector3 size, string label)
        {
            z.transform.position = pos;
            z.size = size;
            z.zoneName = label;
            z.cycle = new[] { GravityMode.Down, GravityMode.Zero };
            z.controllable = true;
            z.autoCycle = false;
            z.affectsPlayers = false;
            z.affectsObjects = false;
            var so = new SerializedObject(z);
            so.FindProperty("mode").enumValueIndex = (int)GravityMode.Zero;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(z);
        }

        static GravityBridge MakeBridge(Transform parent, string name, GravityZone zone, int section, Vector3 scale,
            Vector3 upPos, Vector3 upEuler, Vector3 downPos, Vector3 downEuler, System.Text.StringBuilder log)
        {
            var existing = parent.Find(name);
            GameObject go;
            if (existing != null) go = existing.gameObject;
            else
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BridgePrefab);
                if (prefab == null) { log.AppendLine("bridge prefab missing"); return null; }
                go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.name = name;
                log.AppendLine("gravity bridge added: " + name);
            }
            go.transform.localScale = scale;
            go.transform.SetPositionAndRotation(upPos, Quaternion.Euler(upEuler));
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            var rb = go.GetComponent<Rigidbody>(); if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var gb = go.GetComponent<GravityBridge>(); if (gb == null) gb = go.AddComponent<GravityBridge>();
            gb.zone = zone; gb.section = section;
            gb.upPosition = upPos; gb.upEuler = upEuler;
            gb.downPosition = downPos; gb.downEuler = downEuler;
            EditorUtility.SetDirty(gb);
            return gb;
        }

        static TutorialPrompts Prompts(Transform s)
        {
            var sys = s.Find("GameSystems"); if (sys == null) sys = s;
            var t = sys.Find("TutorialPrompts");
            if (t == null) { t = new GameObject("TutorialPrompts").transform; t.SetParent(sys, false); }
            var tp = t.GetComponent<TutorialPrompts>(); return tp != null ? tp : t.gameObject.AddComponent<TutorialPrompts>();
        }

        /// <summary>Level 1 opens with a floating bridge: E drops it into a ramp up to the next island.</summary>
        static void GravityLesson001(Transform s, System.Text.StringBuilder log)
        {
            var env = s.Find("Environment");
            var play = s.Find("Gameplay");
            Kill(play.Find("5.1 Launch/TiltingPlatform"), log);
            Kill(play.Find("5.1 Launch/LooseSlab"), log);

            var zone = play.Find("Zones/Zone_Slab Field")?.GetComponent<GravityZone>();
            if (zone == null) { log.AppendLine("slab zone missing"); return; }
            SetupZone(zone, new Vector3(13.5f, 5f, 0f), new Vector3(11f, 12f, 7f), "Floating Bridge");

            // ramp from the dock edge (9.4, 0) up to the debris island (17.6, 2.05): 14 degrees, 8.5 m
            MakeBridge(env.Find("5.1 Broken Launch Platform"), "GravityBridge", zone, zone.section, new Vector3(2.0f, 1f, 1.6f),
                new Vector3(13.5f, 7.6f, 0f), new Vector3(6f, 0f, -5f),
                new Vector3(13.5f, 1.0f, 0f), new Vector3(0f, 0f, 14f), log);

            var tut = Prompts(s);
            tut.teachMovement = true; tut.zone = zone; tut.promptX = 8.3f; tut.crossedX = 18.3f; tut.teachGravityOff = true;
            tut.kicker = "TRAINING"; tut.thing = "bridge"; tut.showFromX = -9999f;
            tut.doneText = "Nice! E switches gravity on and off. You'll need it again.";
            EditorUtility.SetDirty(tut);
            SetHint(play, "Hint_5.1  Broken Launch Platform", "Broken Launch Platform", "The bridge is floating. Press E to turn gravity ON and drop it.");
        }

        /// <summary>Level 2: the broken hall floor floats above a pit; drop it with E. Plus the stray crates go.</summary>
        static void GravityLesson002(Transform s, System.Text.StringBuilder log)
        {
            var env = s.Find("Environment");
            var play = s.Find("Gameplay");
            KillWhere(env.Find("6.7 Debris Storm"), n => n.StartsWith("Crate"), log);
            var floors = play.Find("Broken Floors");
            if (floors != null)
                foreach (var f in Children(floors))
                    if (f.name == "BrokenFloor" && f.position.x > 110f && f.position.x < 124f) Kill(f, log);

            var zones = play.Find("Zones"); if (zones == null) zones = play;
            var zt = zones.Find("Zone_Floating Floor");
            if (zt == null) { zt = new GameObject("Zone_Floating Floor").transform; zt.SetParent(zones, false); }
            var zone = zt.GetComponent<GravityZone>(); if (zone == null) zone = zt.gameObject.AddComponent<GravityZone>();
            var wall = zones.Find("Zone_Wall Walk Field")?.GetComponent<GravityZone>();
            zone.section = wall != null ? wall.section + 2 : zone.section;
            SetupZone(zone, new Vector3(118f, 8f, 0f), new Vector3(10f, 9f, 7f), "Floating Floor");

            MakeBridge(env.Find("6.7 Debris Storm"), "GravityFloor", zone, zone.section, new Vector3(2.0f, 1f, 1.45f),
                new Vector3(118f, 10f, 0f), new Vector3(0f, 0f, 6f),
                new Vector3(118f, 5.0f, 0f), Vector3.zero, log);

            var tut = Prompts(s);
            tut.teachMovement = false; tut.zone = zone; tut.promptX = 109f; tut.crossedX = 123f; tut.teachGravityOff = false;
            tut.kicker = "GRAVITY"; tut.thing = "floor"; tut.showFromX = 104f;
            tut.doneText = "Floor's down. Keep moving!";
            EditorUtility.SetDirty(tut);
        }

        static Transform Root(UnityEngine.SceneManagement.Scene scene, string name)
        {
            foreach (var g in scene.GetRootGameObjects()) if (g.name == name) return g.transform;
            return null;
        }

        static List<Transform> Children(Transform t)
        {
            var l = new List<Transform>();
            if (t != null) foreach (Transform c in t) l.Add(c);
            return l;
        }

        static void Kill(Transform t, System.Text.StringBuilder log)
        {
            if (t == null) return;
            log.AppendLine("removed " + t.name);
            Object.DestroyImmediate(t.gameObject);
        }

        static void KillWhere(Transform parent, System.Func<string, bool> match, System.Text.StringBuilder log)
        {
            foreach (var c in Children(parent)) if (match(c.name)) Kill(c, log);
        }

        static void SetHint(Transform play, string name, string title, string message)
        {
            var h = play.Find("Hints/" + name);
            if (h == null) return;
            var hint = h.GetComponent<HintTrigger>();
            if (hint == null) return;
            var so = new SerializedObject(hint);
            var m = so.FindProperty("message"); if (m != null) m.stringValue = message;
            var st = so.FindProperty("sectionTitle"); if (st != null) st.stringValue = title;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
