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
            if (s2 != null) AirlockGate002(s2, log);
            foreach (var n in new[] { "Level_Stage3", "Level_Stage4", "Level_Stage5" })
            { var sx = Root(scene, n); if (sx != null) { SwingingCables(sx, log); FasterCollapse(sx, log); } }
            var s4 = Root(scene, "Level_Stage4");
            if (s4 != null) { DebrisFall004(s4, log); HideZoneBoxes(s4, log); }
            var s3 = Root(scene, "Level_Stage3");
            if (s3 != null) HideZoneBoxes(s3, log);
            var s5 = Root(scene, "Level_Stage5");
            if (s5 != null) { Level005(s5, log); Hurdles005(s5, log); HideZoneBoxes(s5, log); }
            Level007(scene, log);
            TextPass(scene, log);
            var s6 = Root(scene, "Level_Stage6");
            if (s6 != null) Crusher006(s6, log);
            HintPass(scene, log);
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
            // the 5.1 board sat between the two crates at the broken edge and read as a stray red box
            KillWhere(play.Find("Boards"), n => n.Contains("5.1  Broken Launch Platform"), log);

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
            // 6.6 relay bulkhead: sunk into the deck so only a knee-high lip (~1.1 m) is left: an easy hop
            var relayDoor = s.Find("Gameplay/6.6 Relays/Bulkhead")?.GetComponent<Door>();
            if (relayDoor != null)
                foreach (var part in relayDoor.parts)
                    if (part != null && part.position.y > 4f) { part.position += Vector3.down * 2.9f; EditorUtility.SetDirty(part); log.AppendLine("lowered " + part.name); }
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

            // Q lesson: the bridge can be frozen while it floats away
            var gbr = env.Find("5.1 Broken Launch Platform/GravityBridge");
            Nullifiable nf = null;
            if (gbr != null)
            {
                nf = gbr.GetComponent<Nullifiable>();
                if (nf == null) nf = gbr.gameObject.AddComponent<Nullifiable>();
                nf.displayName = "Bridge"; nf.allowSteer = false; nf.holdDuration = 6f; nf.requiresWeightless = false;
                EditorUtility.SetDirty(nf);
            }
            var tut = Prompts(s);
            tut.freezeTarget = nf;
            tut.teachMovement = true; tut.zone = zone; tut.promptX = 8.3f; tut.crossedX = 18.3f; tut.teachGravityOff = true;
            tut.kicker = "TRAINING"; tut.thing = "bridge"; tut.showFromX = -9999f;
            tut.doneText = "Nice! E turns gravity on and off. Q freezes things, Q again unfreezes them.";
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
            // the Level 1 opening already teaches every key: no instruction cards after that
            tut.gameObject.SetActive(false);
        }

        /// <summary>Level 2 airlock: the exit bulkhead keeps rising and slamming down; time the run under it.
        /// The cell/console/countdown puzzle that used to open it is switched off (kept in the scene, inactive).</summary>
        static void AirlockGate002(Transform s, System.Text.StringBuilder log)
        {
            var play = s.Find("Gameplay");
            var air = play.Find("6.4 Airlock");
            if (air == null) return;
            Door exit = null;
            foreach (var d in air.GetComponentsInChildren<Door>(true))
                if (d.parts != null && d.parts.Length > 0 && d.parts[0].position.x > 64f) exit = d;
            if (exit == null) { log.AppendLine("airlock exit door missing"); return; }
            exit.enabled = false;
            EditorUtility.SetDirty(exit);

            var gate = exit.GetComponent<CyclingGate>();
            if (gate == null) { gate = exit.gameObject.AddComponent<CyclingGate>(); log.AppendLine("airlock exit now a cycling gate"); }
            gate.parts = exit.parts;
            gate.lift = exit.openOffsets != null && exit.openOffsets.Length > 0 ? exit.openOffsets[0].y : 4.2f;
            gate.openTime = 2.4f; gate.closedTime = 1.8f; gate.riseSpeed = 4f; gate.dropSpeed = 9f; gate.warnTime = 0.7f;

            // a thin trigger along the gate's bottom edge shoves anyone under it back out while it drops
            var host = exit.parts[0];
            var cr = host.Find("Crusher");
            if (cr == null) { cr = new GameObject("Crusher").transform; cr.SetParent(host, false); }
            float minY = float.MaxValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var part in exit.parts)
            {
                var r = part.GetComponent<Renderer>();
                if (r == null) continue;
                minY = Mathf.Min(minY, r.bounds.min.y); minZ = Mathf.Min(minZ, r.bounds.min.z); maxZ = Mathf.Max(maxZ, r.bounds.max.z);
            }
            cr.position = new Vector3(host.position.x, minY + 0.35f, (minZ + maxZ) * 0.5f);
            cr.rotation = Quaternion.identity;
            var ls = host.lossyScale;
            cr.localScale = new Vector3(1.1f / ls.x, 0.7f / ls.y, (maxZ - minZ) / ls.z);
            var box = cr.GetComponent<BoxCollider>(); if (box == null) box = cr.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true; box.size = Vector3.one; box.center = Vector3.zero;
            var hz = cr.GetComponent<Hazard>(); if (hz == null) hz = cr.gameObject.AddComponent<Hazard>();
            hz.effect = HazardEffect.Knockback; hz.knockSpeed = 9f; hz.knockUp = 3f; hz.knockDirection = Vector3.zero; hz.armed = false;
            gate.crusher = hz;
            EditorUtility.SetDirty(gate);

            foreach (var name in new[] { "CountdownTrigger", "Pad", "PadTrigger", "PowerCell", "SocketRing", "Socket_aircell", "AirlockSuccess" })
                foreach (var c in Children(air))
                    if (c.name == name && c.gameObject.activeSelf) { c.gameObject.SetActive(false); log.AppendLine("airlock puzzle off: " + name); }

            // the 2 m pit under the gate (x 64-66) gets a threshold plate so the run is about timing, not a blind jump
            var host0 = exit.parts[0];
            var envAir = s.Find("Environment");
            Transform tile = null;
            foreach (var mf in s.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name.StartsWith("Station_Floor_4x4") && Mathf.Abs(mf.transform.position.x - 68f) < 0.6f && Mathf.Abs(mf.transform.position.y - 5f) < 0.2f) { tile = mf.transform; break; }
            if (tile != null && tile.parent.Find("GateThreshold") == null)
            {
                var th = Object.Instantiate(tile.gameObject, tile.parent);
                th.name = "GateThreshold";
                th.transform.localScale = new Vector3(tile.localScale.x * 0.52f, tile.localScale.y, tile.localScale.z);
                th.transform.position = new Vector3(65f, tile.position.y, tile.position.z);
                log.AppendLine("airlock gate threshold plate added");
            }

            SetHint(play, "Hint_6.4  Airlock Timer", "Airlock", "The exit door keeps slamming up and down. Wait for it to rise, then run under before it drops.");
        }

        /// <summary>Level 4, 7.6 Final Debris Fall: the jump blocks you see were 2-4 m off the invisible decks you land on.
        /// The invisible decks go; the visible blocks become the route, evenly spaced on the walking line.</summary>
        static void DebrisFall004(Transform s, System.Text.StringBuilder log)
        {
            var deb = s.Find("Gameplay/7.6 Debris");
            if (deb != null)
                foreach (var c in Children(deb))
                    if (c.name.StartsWith("Deck") && c.gameObject.activeSelf) { c.gameObject.SetActive(false); log.AppendLine("L4 invisible deck off: " + c.name); }
            var env = s.Find("Environment/7.6 Final Debris Fall");
            if (env == null) return;
            // checkpoint deck ends at x 114.1 (top 1.7), docking starts at 137.9 (top -0.2): five blocks, ~1.5 m gaps
            bool wasActive = s.gameObject.activeSelf;
            s.gameObject.SetActive(true); // renderer bounds are empty while the level root is off
            float[] xs = { 117.1f, 121.55f, 126.0f, 130.45f, 134.9f };
            float[] tops = { 1.9f, 1.4f, 1.9f, 0.9f, 0.3f };
            for (int i = 0; i < xs.Length; i++)
            {
                var b = env.Find("Platform_Metal_2x2[" + i + "]");
                if (b == null) continue;
                var r = b.GetComponent<Renderer>();
                if (b.localScale.x < 1.2f) b.localScale = new Vector3(b.localScale.x * 1.25f, b.localScale.y, b.localScale.z);
                b.position = new Vector3(xs[i], b.position.y, 0f);
                Physics.SyncTransforms();
                float top = r != null ? r.bounds.max.y : b.position.y;
                float zc = r != null ? r.bounds.center.z : 0f;
                b.position += new Vector3(0f, tops[i] - top, -zc);
            }
            s.gameObject.SetActive(wasActive);
            log.AppendLine("L4 debris-fall blocks lined up");
        }

        /// <summary>7.3 Falling Cable Trap: the cables swing like pendulums instead of slamming down.
        /// They sweep left-right on screen (along X), each a little behind the last.</summary>
        static void SwingingCables(Transform s, System.Text.StringBuilder log)
        {
            var play = s.Find("Gameplay");
            var cables = play != null ? play.Find("7.3 Cables") : null;
            if (cables == null) return;
            int i = 0;
            foreach (var c in Children(cables))
            {
                var d = c.GetComponent<CableDropper>();
                if (d == null) continue;
                d.swing = true; d.swingAngle = 38f; d.swingPeriod = 3.2f; d.offset = i * 0.48f;
                // camera looks along +Z, so swinging in the X-Y plane reads as left-right on screen;
                // small phase steps make a wave so neighbouring cables never cross
                d.swingAxis = Vector3.forward;
                // hang the tip just over knee height and make only its last 1.6 m dangerous: the cable is a threat
                // as it sweeps through the bottom of its arc, and safe to run under once it has swung away
                if (d.transform.position.y < 9f) d.transform.position += Vector3.up * 0.9f;
                var hit = c.Find("CableHit");
                var box = hit != null ? hit.GetComponent<BoxCollider>() : null;
                if (box != null)
                {
                    hit.localPosition = new Vector3(hit.localPosition.x, -7.5f, hit.localPosition.z);
                    box.size = new Vector3(box.size.x, 1.6f, box.size.z);
                    EditorUtility.SetDirty(box); EditorUtility.SetDirty(hit);
                }
                EditorUtility.SetDirty(d);
                i++;
            }
            const string text = "Damaged cables swing across the passage. Wait for one to swing away, then run under it.";
            SetHint(play, "Hint_7.3  Falling Cable Trap", "7.3  Swinging Cable Trap", text);
            var board = play.Find("Boards/Board_7.3  Falling Cable Trap")?.GetComponent<InfoBoard>();
            if (board != null)
            {
                if (board.title != null) { board.title.text = "7.3  SWINGING CABLE TRAP"; EditorUtility.SetDirty(board.title); }
                if (board.body != null) { board.body.text = "Damaged cables swing across the passage.\nWait for one to swing away, then run under."; EditorUtility.SetDirty(board.body); }
            }
            log.AppendLine(s.name + ": " + i + " cables now swing");
        }

        /// <summary>7.2 collapsing bridge: pieces crack and drop much sooner, so the run feels urgent.</summary>
        static void FasterCollapse(Transform s, System.Text.StringBuilder log)
        {
            var br = s.Find("Gameplay/7.2 Bridge");
            if (br == null) return;
            foreach (var t in br.GetComponentsInChildren<TimedPowerDown>(true))
            {
                t.startDelay = 0.4f; t.interval = 1.2f; t.warnTime = 0.8f;
                EditorUtility.SetDirty(t);
            }
            foreach (var c in br.GetComponentsInChildren<CrumblePlatform>(true))
            {
                c.crackTime = 0.8f; c.fallTime = 0.7f;
                EditorUtility.SetDirty(c);
            }
            log.AppendLine(s.name + ": bridge collapses faster");
        }

        /// <summary>Level 5 opening (and the 145 m copy): the floating slabs and sunken tilting platforms become a plain
        /// jump run, gaps ~3.3 m, steps under 1 m. The zero-G slab fields are switched off and the world boards hidden
        /// (instructions only live in the Level 1 opening).</summary>
        static void Level005(Transform s, System.Text.StringBuilder log)
        {
            var play = s.Find("Gameplay");
            // name, which copy (by current x), new centre x, new top y
            var plan = new (string name, float nearX, float cx, float top)[]
            {
                ("LooseSlab", 11.3f, 10.2f, 1.2f),
                ("TiltingPlatform", 17.5f, 16.9f, 1.6f),
                ("LooseSlab", 22.8f, 23.6f, 1.8f),
                ("TiltingPlatform", 29.1f, 30.3f, 1.4f),
                ("LooseSlab", 35.6f, 37.0f, 1.2f),
                ("LooseSlab", 146.2f, 147.5f, 0.2f),
            };
            var all = new List<Transform>(play.GetComponentsInChildren<Transform>(true));
            foreach (var step in plan)
            {
                Transform best = null; float bd = 2.5f;
                foreach (var t in all)
                {
                    if (t.name != step.name) continue;
                    float d = Mathf.Abs(t.position.x - step.nearX);
                    if (d < bd) { bd = d; best = t; }
                }
                if (best == null) { log.AppendLine("L5: no " + step.name + " near " + step.nearX); continue; }
                if (step.name == "LooseSlab")
                {
                    // a fixed stepping stone now: no physics, no freeze target
                    var rb = best.GetComponent<Rigidbody>(); if (rb != null) { rb.isKinematic = true; rb.useGravity = false; EditorUtility.SetDirty(rb); }
                    foreach (var mb in best.GetComponents<MonoBehaviour>())
                        if (mb is GravityAffected || mb is Nullifiable || mb is Respawnable || mb is PlateWeight) { mb.enabled = false; EditorUtility.SetDirty(mb); }
                    best.position = new Vector3(step.cx, step.top - 0.1f, best.position.z);
                }
                else best.position = new Vector3(step.cx + 0.1f, step.top - 0.4f, best.position.z);
                best.rotation = Quaternion.identity;
                EditorUtility.SetDirty(best);
                all.Remove(best);
            }
            var zones = play.Find("Zones");
            if (zones != null) foreach (var z in Children(zones)) if (z.name.StartsWith("Zone_Slab Field") && z.gameObject.activeSelf) { z.gameObject.SetActive(false); EditorUtility.SetDirty(z.gameObject); }
            var boards = play.Find("Boards");
            if (boards != null && boards.gameObject.activeSelf) { boards.gameObject.SetActive(false); EditorUtility.SetDirty(boards.gameObject); }
            log.AppendLine("L5 opening is a plain jump run");
        }

        /// <summary>Level 5 hurdles, rebuilt to bite: blinking stepping stones, a faster phase run, a four-blade orbit deck,
        /// a cross-shaped sweeper, deeper lifts, a slamming gate, a faster ring and a harder last stand with a clear prompt.</summary>
        static void Hurdles005(Transform s, System.Text.StringBuilder log)
        {
            var play = s.Find("Gameplay");

            // 1. the opening stepping stones (and the 147 m one) blink out in a wave
            int k = 0;
            foreach (var slab in play.GetComponentsInChildren<Transform>(true))
            {
                if (slab.name != "LooseSlab") continue;
                var ph = slab.GetComponent<PhasePlatform>(); if (ph == null) ph = slab.gameObject.AddComponent<PhasePlatform>();
                ph.solidTime = 2.4f; ph.warnTime = 0.8f; ph.goneTime = 1.3f; ph.offset = (slab.position.x * 0.13f) % 4.5f;
                EditorUtility.SetDirty(ph); k++;
            }

            // 2. the phase run: shorter solid time, longer gaps, a quicker wave
            var eh = play.Find("7.9 Event Horizon Run");
            if (eh != null)
            {
                foreach (var ph in eh.GetComponentsInChildren<PhasePlatform>(true))
                {
                    ph.solidTime = 2.2f; ph.warnTime = 0.7f; ph.goneTime = 1.4f;
                    ph.offset = -0.65f * Mathf.Round((ph.transform.position.x - 49.9f) / 4.3f);
                    EditorUtility.SetDirty(ph);
                }

                // 3. orbit deck: faster arms, four blades instead of two
                var arms = eh.Find("EH_OrbitArms");
                if (arms != null)
                {
                    var rot = arms.GetComponent<Rotator>(); if (rot != null) { rot.degreesPerSecond = 62f; EditorUtility.SetDirty(rot); }
                    var s0 = arms.Find("EH_Shard0"); var s1 = arms.Find("EH_Shard1");
                    if (s0 != null && arms.Find("EH_Shard2") == null)
                        foreach (var src in new[] { s0, s1 })
                        {
                            if (src == null) continue;
                            var copy = Object.Instantiate(src.gameObject, arms).transform;
                            copy.name = src == s0 ? "EH_Shard2" : "EH_Shard3";
                            copy.localPosition = Quaternion.Euler(0f, 90f, 0f) * src.localPosition;
                            copy.localRotation = Quaternion.Euler(0f, 90f, 0f) * src.localRotation;
                        }
                }

                // 4. walkway sweeper: faster, and a second beam across it (jump it twice per turn)
                var piv = eh.Find("EH_SweeperPivot");
                if (piv != null)
                {
                    var rot = piv.GetComponent<Rotator>(); if (rot != null) { rot.degreesPerSecond = 78f; EditorUtility.SetDirty(rot); }
                    var beam = piv.Find("EH_SweeperBeam");
                    if (beam != null && piv.Find("EH_SweeperBeam2") == null)
                    {
                        var b2 = Object.Instantiate(beam.gameObject, piv).transform;
                        b2.name = "EH_SweeperBeam2";
                        b2.localPosition = beam.localPosition;
                        b2.localRotation = Quaternion.Euler(0f, 90f, 0f) * beam.localRotation;
                    }
                }

                // 5. lifts: bigger swings, out of step
                foreach (var bp in eh.GetComponentsInChildren<BobbingPlatform>(true))
                {
                    bp.amplitude = new Vector3(0f, 2.0f, 0f);
                    bp.period = bp.name.EndsWith("0") ? 3.2f : 4.1f;
                    EditorUtility.SetDirty(bp);
                }
            }

            // 6. the gravity-gap door slams up and down instead of opening for a pressure plate
            var gap = play.Find("5.2 Gravity Gap");
            var door = gap != null ? gap.Find("door") : null;
            if (door != null)
            {
                var pd = gap.GetComponentInChildren<PressureDoor>(true);
                if (pd != null) { pd.enabled = false; EditorUtility.SetDirty(pd); }
                var gate = door.GetComponent<CyclingGate>(); if (gate == null) gate = door.gameObject.AddComponent<CyclingGate>();
                gate.parts = new[] { door };
                gate.lift = 4.6f; gate.openTime = 1.7f; gate.closedTime = 1.5f; gate.riseSpeed = 5f; gate.dropSpeed = 11f; gate.warnTime = 0.6f;
                var cr = door.Find("Crusher");
                if (cr == null) { cr = new GameObject("Crusher").transform; cr.SetParent(door, false); }
                Bounds db = new Bounds(door.position, Vector3.zero); bool first = true;
                foreach (var col in door.GetComponentsInChildren<Collider>(true)) { if (col.isTrigger) continue; if (first) { db = col.bounds; first = false; } else db.Encapsulate(col.bounds); }
                cr.position = new Vector3(db.center.x, db.min.y + 0.35f, 0f);
                cr.rotation = Quaternion.identity;
                var ls = door.lossyScale;
                cr.localScale = new Vector3(1.6f / ls.x, 0.7f / ls.y, 7f / ls.z);
                var box = cr.GetComponent<BoxCollider>(); if (box == null) box = cr.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true; box.size = Vector3.one; box.center = Vector3.zero;
                var hz = cr.GetComponent<Hazard>(); if (hz == null) hz = cr.gameObject.AddComponent<Hazard>();
                hz.effect = HazardEffect.Knockback; hz.knockSpeed = 9f; hz.knockUp = 3f; hz.knockDirection = Vector3.zero; hz.armed = false;
                gate.crusher = hz;
                EditorUtility.SetDirty(gate);
            }

            // 7. the ring turns faster
            var ring = play.Find("7.4 Ring/RingWalkway")?.GetComponent<Rotator>();
            if (ring != null) { ring.degreesPerSecond = 22f; EditorUtility.SetDirty(ring); }

            // 8. last stand: longer, more strikes, and a clear "stay in the circle" prompt
            var hold = play.Find("Adventure/RepairRing")?.GetComponent<RepairHold>();
            if (hold != null)
            {
                hold.seconds = 20f; hold.strikeEvery = 1.4f; hold.telegraph = 1.1f;
                hold.label = "STAY IN THE CIRCLE";
                hold.startMessage = "Repair started! Stay inside the circle and dodge the strikes";
                hold.doneMessage = "Repair complete! The ship is ready";
                hold.approachMessage = "Step into the circle and stay inside it to repair the ship";
                hold.outsideMessage = "Get back in the circle! The repair is slipping";
                EditorUtility.SetDirty(hold);

                var sign = hold.transform.Find("CirclePrompt");
                if (sign == null)
                {
                    sign = new GameObject("CirclePrompt").transform;
                    sign.SetParent(hold.transform, false);
                }
                sign.position = hold.transform.position + new Vector3(0f, 2.4f, 6.4f); // just behind the ring, below the HUD countdown
                sign.rotation = Quaternion.identity;
                var tm = sign.GetComponent<TextMesh>(); if (tm == null) tm = sign.gameObject.AddComponent<TextMesh>();
                TextMesh styleFrom = null;
                foreach (var t in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (t != tm && t.font != null) { styleFrom = t; break; }
                if (styleFrom != null)
                {
                    tm.font = styleFrom.font;
                    sign.GetComponent<MeshRenderer>().sharedMaterial = styleFrom.GetComponent<MeshRenderer>().sharedMaterial;
                }
                tm.text = "STAY IN THE CIRCLE\nTO REPAIR THE SHIP";
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
                tm.fontSize = 64; tm.characterSize = 0.065f; tm.color = new Color(0.45f, 0.95f, 1f);
                EditorUtility.SetDirty(tm);
            }
            var goal = play.Find("FinishGoal")?.GetComponent<GoalTrigger>();
            if (goal != null) { goal.waitingForCondition = "Stay inside the repair circle until the repair is done!"; EditorUtility.SetDirty(goal); }
            // 9. checkpoints: the old ones sat past the end of the level; one before every hurdle now
            var moves = new (string name, float x, float y, string label)[]
            {
                ("CheckpointTrigger_Cable_Trap", 45.3f, 0f, "Phase Run"),
                ("CheckpointTrigger_Zero-G_Gap", 75.5f, 0f, "Orbit Deck"),
                ("CheckpointTrigger_Event_Horizon", 90.7f, 0f, "Sweeper"),
                ("CheckpointTrigger_Orbit_Gate", 110.9f, 0f, "Lifts"),
                ("CheckpointTrigger_Sweeper", 126.5f, 0.5f, "Slam Gate"),
                ("CheckpointTrigger_Lifts", 137.0f, 0.5f, "The Ring"),
                ("CheckpointTrigger_Ship", 170.5f, -0.9f, "Ring Crossed"),
            };
            foreach (var cp in play.GetComponentsInChildren<Checkpoint>(true))
                foreach (var m in moves)
                    if (cp.name == m.name)
                    {
                        cp.transform.position = new Vector3(m.x, m.y, 0f);
                        cp.label = m.label;
                        // spawn right on the checkpoint: the old offsets dropped players off narrow ledges (respawn loop)
                        cp.spawnOffsets = new[] { new Vector3(0f, 1.1f, 0f), new Vector3(0.8f, 1.1f, 0f) };
                        EditorUtility.SetDirty(cp); EditorUtility.SetDirty(cp.transform);
                    }
            // old checkpoints that now sit over blinking platforms (respawn loop) or out of order: off
            foreach (var cp in play.GetComponentsInChildren<Checkpoint>(true))
                if (cp.name == "CheckpointTrigger_Ring_Walkway" || cp.name == "CheckpointTrigger_Debris_Fall" || cp.name == "CheckpointTrigger_Docking_Platform")
                    if (cp.gameObject.activeSelf) { cp.gameObject.SetActive(false); EditorUtility.SetDirty(cp.gameObject); }
            log.AppendLine("L5 hurdles rebuilt (" + k + " blinking slabs)");
        }

        /// <summary>Every story/instruction text up to Level 5, rewritten for the game as it plays now: one astronaut with both
        /// powers, controls taught only in the Level 1 opening, no world boards with old A/B instructions.</summary>
        static void TextPass(UnityEngine.SceneManagement.Scene scene, System.Text.StringBuilder log)
        {
            // one story arc: every level finds what the engine still needs; it only comes online in Level 7
            var title = new[]
            {
                "STAGE 1 — THE WRECK FIELD", "STAGE 2 — THE BROKEN STATION", "STAGE 3 — THE COLLAPSE", "STAGE 4 — EVENT HORIZON",
                "STAGE 5 — THE REPAIR BAY", "STAGE 6 — THE SHIP GRAVEYARD", "STAGE 7 — ENGINE ONLINE",
            };
            var intro = new[]
            {
                "Our ship's engine is broken. There is a station on the other side of this wreckage. It has the parts we need.\n\nGet to the station door.",
                "Gravity in this station is broken. Floors float and doors slam.\n\nThe engine core we need is in the vault at the far end. Go and get it.",
                "We have the engine core, but the station is falling apart.\n\nCarry the core back to the ship. Don't stop!",
                "Our ship drifted near a dead star. Its pull is breaking the bridges.\n\nReach the ship before the light goes out.",
                "The core is in, but the engine's wires are burned.\n\nGet to the repair bay. Stand in the repair circle until the repair is done.",
                "The engine still needs reactor parts. They are on the other side of this ship graveyard.\n\nRide the cranes across. Press Q to freeze a swinging seat. Press E to flip gravity where the floor ends.",
                "The last 3 reactor parts are here. A big robot, the Warden, guards them.\n\nBeat the Warden: press Q to freeze it, then E to hit it. Find the 3 parts, put them in the hub, then run to the launch pad.",
            };
            var objective = new[] { "Reach the Station", "Find the Engine Core", "Get the Core to the Ship", "Reach the Ship", "Fix the Wiring", "Cross the Graveyard", "Beat the Warden" };
            var doneTitle = new[] { "STATION REACHED", "CORE FOUND", "OUT OF THE STATION", "ABOARD THE SHIP", "WIRING FIXED", "THROUGH THE GRAVEYARD", "ENGINE ONLINE" };
            var doneText = new[]
            {
                "You made it to the station. The engine core is somewhere inside.",
                "You have the engine core! But the station is starting to fall apart.\nGet the core back to the ship, fast!",
                "The core is out. But the ship drifted near a dead star. We have to cross to reach it.",
                "We're on the ship and the core is in. But the engine still won't start: its wires are burned.",
                "The wires are fixed. Last thing: the engine needs reactor parts. They are in the ship graveyard.",
                "We're through the graveyard. The reactor parts are just ahead, and something is guarding them.",
                "The reactor is working. The engine is ONLINE, and the ship is flying again.\n\nWe're going home... for now.",
            };
            for (int i = 0; i < 7; i++)
            {
                var root = Root(scene, "Level_Stage" + (i + 1));
                if (root == null) continue;
                foreach (var sm in root.GetComponentsInChildren<StageManager>(true))
                {
                    sm.stageTitle = title[i];
                    sm.introText = intro[i]; sm.objectiveText = objective[i]; sm.completeTitle = doneTitle[i]; sm.completeText = doneText[i];
                    EditorUtility.SetDirty(sm);
                }
                // world boards carried the old two-player instructions: off everywhere up to Level 5
                foreach (var b in root.GetComponentsInChildren<InfoBoard>(true))
                    if (b.gameObject.activeSelf) { b.gameObject.SetActive(false); EditorUtility.SetDirty(b.gameObject); }
            }

            // cutscenes, written for one pilot and the ship's computer (the game is solo now)
            foreach (var cs in Resources.FindObjectsOfTypeAll<Cutscene>())
            {
                if (!cs.gameObject.scene.IsValid()) continue;
                string[] script = cs.transform.root.name == "Level_Intro" ? IntroScript
                                : cs.transform.root.name == "Level_Outro" ? OutroScript : null;
                if (script == null || cs.lines.Count != script.Length) { log.AppendLine("cutscene skipped: " + cs.transform.root.name + " lines " + cs.lines.Count); continue; }
                var ordered = new List<CutsceneLine>(cs.lines);
                ordered.Sort((a, b) => a.time.CompareTo(b.time));
                for (int i = 0; i < script.Length; i++)
                {
                    int bar = script[i].IndexOf('|');
                    string who = script[i].Substring(0, bar), text = script[i].Substring(bar + 1);
                    ordered[i].speaker = who;
                    ordered[i].text = text;
                }
                EditorUtility.SetDirty(cs);
            }
            log.AppendLine("text pass done");
        }

        // "speaker|line". Empty speaker = narration. PILOT is you, SHIP is the ship's computer on the radio.
        static readonly string[] IntroScript =
        {
            "|Somewhere in the Shattered Orbit, a small cargo ship limps home...",
            "PILOT|Six more hours and I'm home.",
            "SHIP|Warning. The engine is getting hot.",
            "PILOT|What was that?!",
            "SHIP|The engine core is burning out. We are losing power!",
            "PILOT|There's a platform below. I'm taking us down!",
            "SHIP|Hold on!",
            "PILOT|Still in one piece... Good.",
            "SHIP|The engine core is dead. Pull it out before it blows!",
            "PILOT|Pulling it out... now!",
            "SHIP|It broke. We need new parts to fix our engine.",
            "PILOT|There's a station out there. Over all that wreckage?",
            "SHIP|Your suit can help. Press E to change gravity. Press Q to freeze things.",
            "PILOT|Okay. Let's go and fix our engine.",
        };

        static readonly string[] OutroScript =
        {
            "|The Warden is scrap. The last reactor part is in...",
            "PILOT|Core, wiring, reactor parts. That's everything. Will it work?",
            "SHIP|Checking... Core fixed. Wiring fixed. Reactor ready.",
            "PILOT|Then start it up... now!",
            "SHIP|ENGINE ONLINE! Full power!",
            "PILOT|Listen to that sound. Let's go home.",
            "SHIP|The star won't wait for us. Launching!",
            "|One pilot, one borrowed gravity, and a ship that flies again.",
            "PILOT|Next time, I'm bringing a spare engine.",
        };

        /// <summary>Level 6 crusher gate: the wall waits above, slams down behind you at the checkpoint (solid, no way
        /// back), then follows a little slower once you jump for the next crane.</summary>
        static void Crusher006(Transform s, System.Text.StringBuilder log)
        {
            var cr = s.GetComponentInChildren<ScrapCrusher>(true);
            if (cr == null) return;
            cr.dropHeight = 30f;
            cr.dropTriggerX = 175.6f;
            cr.dropSpeed = 24f;
            cr.speed = 0.95f;
            cr.dropMessage = "The way back is sealed. Keep moving!";
            EditorUtility.SetDirty(cr);
            var wall = cr.transform.Find("Wall");
            if (wall != null)
            {
                var box = wall.GetComponent<BoxCollider>();
                if (box == null) box = wall.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = false;
                EditorUtility.SetDirty(box);
            }
            log.AppendLine("L6 crusher drops in at the checkpoint");
        }

        // hurdle hints for the box on the right, matched on the hint trigger's section title
        static readonly (string key, string hint)[] SideHints =
        {
            // simple words, one job per hint: what to do, then which key
            ("Broken Launch Platform", "Learn the keys on the bridge.\nE = gravity ON / OFF (the bridge drops or floats).\nQ = freeze, Q again = unfreeze."),
            ("Floating Debris Field", "Wait for the laser lights to go off, then run through. Jump over the spinning rod."),
            ("The Cable Drop", "Keep going to the bridge."),
            ("Shaking Bridge", "The bridge breaks under you. Don't stop. Keep running!"),
            ("Scrap Sky", "Bonus path up top. Stand on the lift and press E to float up. Press Q to freeze the slab, then walk on it."),
            ("Broken Gap", "Jump down the two steps to the island."),
            ("Spinning Rod", "Wait for the rod to pass, then jump."),
            ("Falling Wreck", "The island fell. Press E to make it float up. Look at it and press Q to freeze it. Hold Q and move to push it."),
            ("Timed Platform Run", "These platforms fall after you step on them. First press E to float the key platform, then Q to freeze it in the gap. Then run!"),
            ("Station Airlock", "Jump over the broken walkway and step into the light beam."),
            ("Rotating Entry Hall", "The floor turns over. Wait on the green pad. Run when the floor stops."),
            ("Upside-Down Field", "The rail is stuck on the ceiling. Press E to drop it. Hold Q and move to push it to the ledge. Use it as a step."),
            ("Cargo Lift Failure", "The lift is too heavy. Hold Q and move to push the crate off. Then press E to turn gravity back on."),
            ("Cargo Lane", "Keep going to the airlock."),
            ("Airlock", "The door goes up and down. Wait for it to go up, then run under."),
            ("Broken Wall Walk", "No floor here. Press E to walk on the wall. Hold Q and move to push the panel into the hole."),
            ("Power Relay Puzzle", "Watch the lights above the door. Stand on the pads in the same colour order."),
            ("Broken Hall", "Jump over the gaps to reach the vault."),
            ("Vault Lockdown", "Press E so things float. Hold Q and move to push the crate over the ledge. Press E again to drop it on the button."),
            ("Engine Vault", "Grab the engine core. Then step into the light beam."),
            ("Engine Handling", "Take the core back to the ship. Don't drop it!"),
            ("The Sill", "Jump the ledge and the gap. You keep the core."),
            ("Collapsing Cargo Bridge", "The bridge is falling behind you. Run!"),
            ("Last Gap", "Press E to float the bridge plate up. Press Q to freeze it, then walk across on it."),
            ("Swinging Cable Trap", "Wait for the cable to swing away, then run under it."),
            ("Falling Cable Trap", "Cables fall from above. Sparks show where. Wait, then run between them."),
            ("Rotating Ring Walkway", "Walk over the top of the ring. Stay off the red strips."),
            ("Long Zero-Gravity Gap", "Step on the ferry. Hold Q and move to push it across. Press E to lift it into the dock."),
            ("Final Debris Fall", "Red marks show where rocks will land. Run between them."),
            ("Ship Docking Platform", "Hold Q and move to push the plug into the socket. Press E to lift the walkway."),
            ("The Ship", "Step into the light beam to finish."),
            ("PHASE STEPS", "Cross while the steps glow. Wait when they blink."),
            ("ORBIT GATE", "Go between the spinning blades."),
            ("SWEEPER", "Jump over the beam when it comes."),
            ("LIFTS", "Jump on the lifts when they go up."),
            ("The Cranes", "Jump on the swinging seats. Look at a seat and press Q to freeze it. Then walk across."),
            ("Hull Flip", "No way across down here. Press E to walk on the ceiling."),
            ("Breaker Yard", "The cranes swing faster. Press Q to freeze one, then jump on."),
            ("Crusher Gate", "A wall closed behind you and it is coming. Keep moving!"),
            ("The Warden", "Beat the Warden to open the way.\n1. Get close and look at it.\n2. Press Q to freeze it.\n3. Quickly press E to hit it.\nDo this 3 times. A reactor part is in this arena too."),
            ("Reactor Part", "A reactor part is up here (look for the light beam). Walk into it to pick it up. Then ride the shuttle."),
            ("Last Stand", "The Warden is back!\n1. Look at it.\n2. Press Q to freeze it.\n3. Quickly press E to hit it.\n2 more hits.\nGrab the last reactor part here, then walk into the 3 pillars by the ship."),
            ("Reactor Hub", "Walk into the 3 pillars by the ship to put the reactor parts in."),
        };

        // Level 5 was rebuilt, so its old hint triggers sit in the wrong places: new ones in front of each hurdle
        static readonly (float x, float y, string title, string hint)[] Level5Hints =
        {
            (2f, 1.5f, "Jump Run", "Jump across the stones. They vanish, so don't stop on one."),
            (44.5f, 1.5f, "Phase Run", "Cross while the steps glow. Wait when they blink."),
            (74.5f, 1.5f, "Orbit Deck", "Go between the spinning blades."),
            (89.7f, 1.5f, "Sweeper", "Jump over the beam each time it comes."),
            (109.9f, 1.5f, "Lifts", "Hop across as the lifts rise."),
            (125.5f, 1.8f, "Slam Gate", "The door goes up and down. Run under when it is up."),
            (139.5f, 1.5f, "The Ring", "Walk over the top of the ring. Stay off the red strips."),
            (179.5f, 1.5f, "Repair Bay", "Stand in the circle until the repair is done. Move inside it to dodge the hits."),
        };

        // Level 4 is Level 3's route reshuffled plus the dark-star run: its old hint triggers sat in the wrong places
        // and were switched off, which left the level with no help at all. New ones at each section's start.
        static readonly (float x, float y, string title, string hint)[] Level4Hints =
        {
            (13f, 1.5f, "The Ring", "Walk over the top of the ring. Stay off the red middle."),
            (37f, 1.5f, "The Gap", "Press E to float the bridge plate up. Press Q to freeze it, then walk across on it."),
            (47f, 1.5f, "Falling Cables", "Cables fall from above. Sparks show where. Wait, then run between them."),
            (70f, 1.5f, "Falling Bridge", "The bridge breaks behind you. Run! At the end, wait for the laser to switch off."),
            (94f, 1.5f, "Zero-G Gap", "Step on the ferry. Hold Q and move to push it across. Press E to lift it into the dock."),
            (114f, 1.5f, "Falling Rocks", "Red marks show where rocks will land. Run between them."),
            (138f, 1.5f, "Docking", "Hold Q and move to push the plug into the socket. Press E to lift the walkway."),
            (160f, 1.5f, "Loose Slabs", "Jump across the floating slabs. Look at one and press Q to freeze it so it stays still."),
            (178f, 1.5f, "Falling Rocks", "More rocks are coming. Watch the red marks and run between them."),
            (202f, 1.5f, "Phase Steps", "Cross while the steps glow. Wait when they blink."),
            (228f, 1.5f, "Orbit Gate", "Go between the spinning blades."),
            (243f, 1.5f, "Sweeper", "Time slows down here. Jump over the beam when it comes."),
            (263f, 1.5f, "Lifts", "Jump on the lifts when they go up. The ship is just ahead!"),
        };

        static int PlaceHints(Transform level, (float x, float y, string title, string hint)[] table, float height)
        {
            if (level == null) return 0;
            var gp = level.Find("Gameplay");
            var group = gp.Find("SideHints");
            if (group == null) { group = new GameObject("SideHints").transform; group.SetParent(gp, false); }
            group.gameObject.SetActive(true);
            foreach (var (x, y, title, hint) in table)
            {
                var name = "SideHint_" + title.Replace(' ', '_') + "_" + Mathf.RoundToInt(x);
                var t = group.Find(name);
                if (t == null) { t = new GameObject(name).transform; t.SetParent(group, false); }
                t.position = new Vector3(x, y, 0f);
                var box = t.GetComponent<BoxCollider>(); if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true; box.size = new Vector3(2f, height, 12f);
                var h = t.GetComponent<HintTrigger>(); if (h == null) h = t.gameObject.AddComponent<HintTrigger>();
                h.sectionTitle = title; h.sideHint = hint; h.message = ""; h.showMessage = false; h.once = true;
                EditorUtility.SetDirty(h);
            }
            return table.Length;
        }

        static void HintPass(UnityEngine.SceneManagement.Scene scene, System.Text.StringBuilder log)
        {
            int n = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var h in root.GetComponentsInChildren<HintTrigger>(true))
                {
                    if (h.name.StartsWith("SideHint_")) continue;
                    string hint = null;
                    foreach (var (key, text) in SideHints)
                        if (!string.IsNullOrEmpty(h.sectionTitle) && h.sectionTitle.Contains(key)) { hint = text; break; }
                    h.sideHint = hint;
                    h.showMessage = false;
                    if (root.name == "Level_Stage5" && h.gameObject.activeSelf) h.gameObject.SetActive(false);
                    EditorUtility.SetDirty(h); if (hint != null) n++;
                    else if (h.gameObject.activeInHierarchy || h.gameObject.activeSelf) log.AppendLine("no side hint: " + root.name + " / " + h.sectionTitle);
                }

            n += PlaceHints(Root(scene, "Level_Stage4"), Level4Hints, 14f);
            var s5 = Root(scene, "Level_Stage5");
            if (s5 != null)
            {
                var group = s5.Find("Gameplay/SideHints");
                if (group == null) { group = new GameObject("SideHints").transform; group.SetParent(s5.Find("Gameplay"), false); }
                foreach (var (x, y, title, hint) in Level5Hints)
                {
                    var name = "SideHint_" + title.Replace(' ', '_');
                    var t = group.Find(name);
                    if (t == null) { t = new GameObject(name).transform; t.SetParent(group, false); }
                    t.position = new Vector3(x, y, 0f);
                    var box = t.GetComponent<BoxCollider>(); if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
                    box.isTrigger = true; box.size = new Vector3(2f, 5f, 12f);
                    var h = t.GetComponent<HintTrigger>(); if (h == null) h = t.gameObject.AddComponent<HintTrigger>();
                    h.sectionTitle = title; h.sideHint = hint; h.message = ""; h.showMessage = false; h.once = true;
                    EditorUtility.SetDirty(h); n++;
                }
            }
            log.AppendLine("side hints: " + n);
        }

        /// <summary>
        /// Level 7, "Engine Online": the team lead's reactor concept (3 parts, a hub with 3 sockets, a launch countdown
        /// and a launch pad) built into the Warden level. One part waits in the Warden's arena, one on the high deck,
        /// one at the last stand; the hub and the launch pad are on the ship deck past the Warden's barrier.
        /// The 10-part hunt is replaced. The team lead's bare "level 7" root is kept, switched off.
        /// </summary>
        static void Level007(UnityEngine.SceneManagement.Scene scene, System.Text.StringBuilder log)
        {
            var s7 = Root(scene, "Level_Stage7");
            var bare = Root(scene, "level 7");
            if (s7 == null) return;
            var gp = s7.Find("Gameplay");

            // the level flow plays Level_Stage7 as stage 7 again
            var stages = Object.FindFirstObjectByType<GameStages>(FindObjectsInactive.Include);
            var sr = s7.GetComponent<StageRoot>();
            if (stages != null && sr != null && stages.roots.Length > 7)
            {
                if (bare != null && stages.roots[7] != null && stages.roots[7].transform == bare)
                {
                    // keep the bare root's lighting values (it was set up as stage 7) but run the full level
                    var old = stages.roots[7];
                    if (sr.sun == null) sr.sun = s7.Find("Lighting/Sun")?.GetComponent<Light>();
                }
                sr.index = 7;
                stages.roots[7] = sr;
                EditorUtility.SetDirty(stages); EditorUtility.SetDirty(sr);
            }

            var reactor = gp.Find("Reactor");
            if (reactor == null) { reactor = new GameObject("Reactor").transform; reactor.SetParent(gp, false); }

            // the team lead's sockets, finale and launch area move into the level
            if (bare != null)
            {
                // the sockets and finale came in as a prefab instance: unpack it so they can move
                foreach (Transform c in bare)
                    if (PrefabUtility.IsPartOfPrefabInstance(c.gameObject))
                    {
                        var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(c.gameObject);
                        if (outer != null) PrefabUtility.UnpackPrefabInstance(outer, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                        break;
                    }
                foreach (var n in new[] { "Socket_0", "Socket_1", "Socket_2", "leve7finale", "launch area" })
                {
                    var t = bare.Find(n);
                    if (t != null) t.SetParent(reactor, true);
                }
                bare.gameObject.SetActive(false);
                EditorUtility.SetDirty(bare.gameObject);
            }

            var hub = reactor.GetComponent<ReactorHub>(); if (hub == null) hub = reactor.gameObject.AddComponent<ReactorHub>();
            hub.socketLights = new GameObject[3];
            var alarms = new List<Light>();
            for (int i = 0; i < 3; i++)
            {
                var sock = reactor.Find("Socket_" + i);
                if (sock == null) continue;
                sock.position = new Vector3(95.5f + i * 3f, 3f, 4.6f);   // along the deck edge, clear of the Warden
                var box = sock.GetComponent<BoxCollider>();
                if (box != null) { box.isTrigger = true; box.size = new Vector3(2.4f / Mathf.Max(0.01f, sock.lossyScale.x), 3f / Mathf.Max(0.01f, sock.lossyScale.y), 2.4f / Mathf.Max(0.01f, sock.lossyScale.z)); box.center = Vector3.zero; }
                foreach (var c in sock.GetComponentsInChildren<Collider>(true)) if (c != box) c.enabled = false; // the pillar must not block the walk-in
                var light = sock.GetComponentInChildren<Light>(true);
                if (light != null)
                {
                    hub.socketLights[i] = light.gameObject;
                    light.color = new Color(0.4f, 1f, 0.8f); light.range = 6f; light.intensity = 3f;
                    alarms.Add(light);
                }
                var rs = sock.GetComponent<ReactorSocket>(); if (rs != null) rs.socketIndex = i;
            }
            EditorUtility.SetDirty(hub);

            var finale = reactor.GetComponentInChildren<Level7Finale>(true);
            if (finale != null)
            {
                finale.countdownSeconds = 45f;   // the Warden may still be blocking the pad
                finale.alarmLights = alarms.ToArray();
                finale.transform.position = new Vector3(98.5f, 4f, 4.6f);
                EditorUtility.SetDirty(finale);
            }

            // the launch pad: beside the ship, where the old finish was
            var pad = reactor.Find("launch area");
            if (pad != null)
            {
                pad.position = new Vector3(109f, 3.5f, 0f);   // past the Warden's barrier, where the old finish was
                pad.rotation = Quaternion.identity;
                var box = pad.GetComponent<BoxCollider>(); if (box == null) box = pad.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                var ls = pad.lossyScale;
                box.size = new Vector3(3.5f / Mathf.Max(0.01f, ls.x), 3f / Mathf.Max(0.01f, ls.y), 2.6f / Mathf.Max(0.01f, ls.z)); box.center = Vector3.zero;
                if (pad.GetComponent<LaunchPad>() == null) pad.gameObject.AddComponent<LaunchPad>();
                // a light pillar that comes on when the engine does
                var beacon = pad.Find("PadBeacon");
                if (beacon == null)
                {
                    var src = gp.Find("EngineParts/EnginePart_9/Pillar");
                    beacon = src != null ? Object.Instantiate(src.gameObject, pad).transform : new GameObject().transform;
                    beacon.name = "PadBeacon"; beacon.SetParent(pad, true);
                }
                beacon.position = pad.position + Vector3.up * 2f;
                foreach (var c in beacon.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                if (finale != null) finale.padBeacon = beacon.gameObject;
                EditorUtility.SetDirty(pad.gameObject);
            }

            // three reactor parts in place of the 10-part hunt
            var parts = gp.Find("EngineParts");
            var hunt = parts != null ? parts.GetComponent<EnginePartHunt>() : null;
            if (hunt != null) { hunt.enabled = false; EditorUtility.SetDirty(hunt); }
            var spots = new[] { ("EnginePart_1", new Vector3(-12f, 1.3f, 12f)), ("EnginePart_5", new Vector3(58f, 4.3f, -2f)), ("EnginePart_7", new Vector3(93f, 4.3f, -4f)) };
            for (int i = 0; i < 3; i++)
            {
                var name = "ReactorPart_" + (i + 1);
                var holder = reactor.Find(name);
                if (holder == null) { holder = new GameObject(name).transform; holder.SetParent(reactor, false); }
                holder.position = spots[i].Item2;
                var vis = parts != null ? parts.Find(spots[i].Item1) : null;
                if (vis == null) vis = holder.Find(spots[i].Item1);
                if (vis != null && PrefabUtility.IsPartOfPrefabInstance(vis.gameObject))
                {
                    var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(vis.gameObject);
                    if (outer != null) PrefabUtility.UnpackPrefabInstance(outer, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                if (vis != null) { vis.SetParent(holder, true); vis.position = spots[i].Item2; vis.gameObject.SetActive(true); }
                var sph = holder.GetComponent<SphereCollider>(); if (sph == null) sph = holder.gameObject.AddComponent<SphereCollider>();
                sph.isTrigger = true; sph.radius = 1.4f;
                var rp = holder.GetComponent<ReactorPart>(); if (rp == null) rp = holder.gameObject.AddComponent<ReactorPart>();
                rp.partIndex = i;
                rp.visual = vis != null ? vis.gameObject : null;
                rp.handPiece = hunt != null && hunt.handPiecesA != null && hunt.handPiecesA.Length > i ? hunt.handPiecesA[i] : null;
                EditorUtility.SetDirty(rp);
            }
            if (parts != null)
                foreach (Transform c in parts) if (c.gameObject.activeSelf) { c.gameObject.SetActive(false); EditorUtility.SetDirty(c.gameObject); }

            if (s7.GetComponent<Level7Controller>() == null) s7.gameObject.AddComponent<Level7Controller>();

            // the old finish stays off: the launch pad ends the level
            var fin = gp.Find("Escape/FinishGoal"); if (fin != null) fin.gameObject.SetActive(false);

            // hurdle hints for the new beats
            var hints = gp.Find("Hints");
            foreach (var (x, y, title) in new[] { (55f, 3.5f, "Reactor Part"), (89f, 3.5f, "Last Stand") })
            {
                var n = "Hint_" + title;
                var t = hints.Find(n);
                if (t == null) { t = new GameObject(n).transform; t.SetParent(hints, false); }
                t.position = new Vector3(x, y, 0f);
                var box = t.GetComponent<BoxCollider>(); if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true; box.size = new Vector3(2f, 5f, 12f);
                var h = t.GetComponent<HintTrigger>(); if (h == null) h = t.gameObject.AddComponent<HintTrigger>();
                h.sectionTitle = title; h.message = ""; h.showMessage = false;
                EditorUtility.SetDirty(h);
            }

            var oldHub = hints.Find("Hint_Reactor Hub"); if (oldHub != null) oldHub.gameObject.SetActive(false);
            var sm = s7.GetComponentInChildren<StageManager>(true);
            if (sm != null) { sm.isFinalStage = true; sm.enabled = true; EditorUtility.SetDirty(sm); }   // it was switched off when the bare root took over
            log.AppendLine("L7 reactor level built");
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
