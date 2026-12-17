using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity.Chapter2
{
    /// <summary>Runs the six encounters against the authored markers in the station scene.</summary>
    public sealed class Ch2Station : MonoBehaviour
    {
        static string[] ZoneNames => GameFlow.StationRooms;
        static readonly int[] CodeLengths = { 3, 3, 4, 4, 5, 6 };
        public int RoomNumber => level + 1;
        Ch2Enemy hallwayRobot;
        const float MaxHealth = 125f;
        const float InteractionRange = 3.5f;

        enum Phase { Story, Docking, Fight, Keypad, LockerReveal, Locker, Extract, Departure, Complete }
        sealed class Zone
        {
            public Ch2Marker keypad, locker;
            public Ch2LaserGate gate;          // red laser fence across the hall's exit door
            public Transform codePoint;        // where the code is typed: the gate's terminal, or the keypad
            public readonly List<Ch2Enemy> enemies = new List<Ch2Enemy>();
            public readonly List<int> digits = new List<int>();
        }

        sealed class DoorLeaf
        {
            public Transform transform;
            public Vector3 closed, open;
            public Collider[] colliders;
            public int id;
        }

        public static Ch2Station Instance { get; private set; }
        public bool CombatActive => Playing && !showControls && (phase == Phase.Fight || phase == Phase.Locker);
        public bool CinematicActive => phase == Phase.Story || phase == Phase.Docking || phase == Phase.LockerReveal || phase == Phase.Departure || phase == Phase.Complete;
        public bool OwnsInput => phase == Phase.Keypad || CinematicActive;
        public GameObject cinematicRocketPrefab;
        public bool FirstPersonActive => Playing && !OwnsInput && !showControls;

        readonly Zone[] zones = Enumerable.Range(0, ZoneNames.Length).Select(_ => new Zone()).ToArray();
        readonly List<DoorLeaf> doors = new List<DoorLeaf>();
        readonly List<Ch2Marker> hazards = new List<Ch2Marker>();
        readonly List<Ch2Marker> pickups = new List<Ch2Marker>();
        readonly List<(Vector3 pos, Transform visual)> ammoDrops = new List<(Vector3, Transform)>();
        static readonly float[] ExitDoorX = { 40.4f, 80f, 122f, 162f, 200f };
        Ch2Shield shield;
        Ch2LaserGate announceAfter;   // show the next hall's title card once you walk through these lasers
        float nextGateBurn;
        readonly Dictionary<string, Material> robotMaterials = new Dictionary<string, Material>();
        GameObject trackSentry, hoverSkimmer;
        readonly List<Mesh> lockerMeshes = new List<Mesh>();
        readonly List<Checkpoint> checkpoints = new List<Checkpoint>();
        readonly System.Random random = new System.Random();
        PlayerController player;
        Ch2LaserGun gun;
        StageManager stage;
        Checkpoint checkpoint;
        Vector3 extraction;
        int level, attempts;
        float health = MaxHealth;
        float nextHazardTick, retryAt, phaseStart, phaseUntil, digitFlash, noticeUntil, damageUntil;
        Transform rocketVisual, dockCamera, dockApproach, dockedRocket, departureEnd, lockerCamera;
        readonly List<(Transform panel, Vector3 start)> revealPanels = new List<(Transform, Vector3)>();
        string entry = "", notice = "";
        bool ready, closeKeypad, keypadDismissed;
        Phase phase = Phase.Story;
        Zone Current => zones[level];
        bool Playing => stage != null && stage.State == StageState.Playing;
        int Remaining => Current.enemies.Count(enemy => !enemy.Dead);

        void Awake()
        {
            Instance = this;
            useGUILayout = false;
        }

        void Start()
        {
            player = Players.Get(0);
            gun = FindFirstObjectByType<Ch2LaserGun>(FindObjectsInactive.Include);
            stage = GetComponent<StageManager>();
            if (player == null || gun == null || stage == null)
            {
                Debug.LogError("Chapter 2 requires the station player, blaster and StageManager.", this);
                return;
            }

            var markers = FindObjectsByType<Ch2Marker>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(marker => marker.gameObject.scene == gameObject.scene).ToArray();
            trackSentry = Resources.Load<GameObject>("Ch2Robots/TrackSentry");
            hoverSkimmer = Resources.Load<GameObject>("Ch2Robots/HoverSkimmer");
            ConfigureZones(markers);
            ConfigureDoors(markers);
            ConfigureHazards(markers);
            ConfigureCheckpoints(markers);
            pickups.AddRange(markers.Where(marker => marker.Type == "pickup_art"));
            foreach (var pickup in pickups)
                foreach (var collider in pickup.GetComponentsInChildren<Collider>()) collider.enabled = false;

            var start = markers.FirstOrDefault(marker => marker.Type == "player_start" && marker.GetInt("player") == 1);
            extraction = start != null ? start.transform.position + Vector3.up : player.transform.position;
            dockCamera = MarkerTransform(markers, "Cut_Docking_Camera");
            dockApproach = MarkerTransform(markers, "Cut_Docking_RocketApproachStart");
            dockedRocket = MarkerTransform(markers, "Cut_Docking_RocketDocked");
            departureEnd = MarkerTransform(markers, "Cut_Undock_RocketExit");
            lockerCamera = MarkerTransform(markers, "Cut_Locker_Camera_L6");
            if (dockedRocket != null)
                extraction = Vector3.MoveTowards(extraction,
                    new Vector3(dockedRocket.position.x, extraction.y, dockedRocket.position.z), 8f);
            if (cinematicRocketPrefab != null && dockCamera != null && dockApproach != null && dockedRocket != null)
            {
                rocketVisual = Instantiate(cinematicRocketPrefab, transform).transform;
                rocketVisual.name = "Cinematic rocket";
                rocketVisual.localScale *= 0.75f;
                foreach (var collider in rocketVisual.GetComponentsInChildren<Collider>()) collider.enabled = false;
                rocketVisual.gameObject.SetActive(false);
            }

            player.Respawned += OnRespawned;
            mood = gameObject.AddComponent<Ch2ZoneMood>();
            mood.player = player.transform;
            var genAt = new Vector3(-47f, 0f, -8f);
            if (Physics.Raycast(genAt + Vector3.up * 4f, Vector3.down, out var genFloor, 10f, ~0, QueryTriggerInteraction.Ignore)) genAt = genFloor.point;
            generator = Ch2Generator.Spawn(this, player.transform, genAt, -30f);
            shield = gameObject.AddComponent<Ch2Shield>();
            var entrance = checkpoints.FirstOrDefault(point =>
            {
                var marker = point.GetComponent<Ch2Marker>();
                return marker.Level == GameFlow.PendingRoom && marker.Kind == "level_start";
            });
            if (GameFlow.PendingRoom > 1 && entrance != null) level = GameFlow.PendingRoom - 1;
            BuildGates();
            BuildCover(markers);
            if (level == 0) SpawnHallwayRobot();
            Ch2Destruction.Prepare();
            // first-person station movement: never push into walls, walk up small steps, stay on stairs
            player.sweepWalls = true;
            player.stepHeight = 0.38f;
            player.snapToGround = true;
            landingShip = GameObject.Find("Rocket_Crew");
            if (landingShip != null) { shipRestPos = landingShip.transform.position; shipRestRot = landingShip.transform.rotation; }
            if (level == 0) BeginTransition(Phase.Story, float.PositiveInfinity);
            else StartAtRoom(entrance);
            ready = true;
        }

        void StartAtRoom(Checkpoint entrance)
        {
            // Leave a clear route back to the rocket after the final locker.
            for (int i = 0; i < level; i++)
            {
                foreach (var enemy in zones[i].enemies) enemy.gameObject.SetActive(false);
                UpdateLockerMesh(zones[i].locker, true);
                UpdateLockerMesh(zones[i].locker, false);
            }
            generator.SetPowered();
            mood.RestorePower(generator.transform.position);
            phase = Phase.Fight;
            UpdateDoors(immediate: true);
            entrance.SetAsStart(player.playerIndex);
            UpdateCheckpoint();
            player.TeleportTo(entrance.GetSpawn(player.playerIndex));
            if (gun.view != null && gun.view.TryGetComponent(out Ch2FirstPersonCamera cameraRig))
                cameraRig.FaceCorridor();
            player.InputEnabled = true;
            ShowTitle(ZoneNames[level].ToUpperInvariant(), $"ROOM {RoomNumber} · {Remaining} ROBOTS");
        }

        static Transform MarkerTransform(IEnumerable<Ch2Marker> markers, string name)
        {
            var marker = markers.FirstOrDefault(candidate => candidate.name == name);
            return marker == null ? null : marker.transform;
        }

        void BeginTransition(Phase next, float duration)
        {
            phase = next;
            phaseStart = Time.unscaledTime;
            phaseUntil = phaseStart + duration;
            player.InputEnabled = false;
            if (rocketVisual != null)
                rocketVisual.gameObject.SetActive(next == Phase.Departure && departureEnd != null);
            if (next == Phase.Docking) StartLanding();
        }

        // ---------- opening: story text on black, then the rocket flies in and lands in the hangar ----------
        const float LandingTime = 15f, StoryLineTime = 4.6f;
        static readonly string[] StoryLines =
        {
            "Our rocket can fly again. But {Mars} is in danger.",
            "To save Mars, we have to strike {Jupiter}, and for that we need a {missile}.",
            "The only missile is locked inside an old {space station}, far from home.",
            "The station is full of hostile {robots}. Some of them carry the numbers of the locker {code}.",
            "Your goal: {destroy the robots}, collect every code number, open the locker and bring the {missile} back to the rocket.",
        };
        GameObject landingShip;
        Vector3 shipRestPos;
        Quaternion shipRestRot;
        Collider[] shipColliders;
        Light shipGlow;

        void StartLanding()
        {
            Sfx.Play(SfxId.Whoosh, 0.55f, 0.7f);
            Sfx.Play(SfxId.Rumble, 0.35f, 0.8f);
            if (landingShip == null) return;
            shipColliders = landingShip.GetComponentsInChildren<Collider>();
            foreach (var c in shipColliders) c.enabled = false;
            var glow = new GameObject("Engine glow");
            glow.transform.SetParent(landingShip.transform, false);
            glow.transform.localPosition = new Vector3(0f, 1f, 9f);   // the engines sit on the ship's +z side
            shipGlow = glow.AddComponent<Light>();
            shipGlow.type = LightType.Point;
            shipGlow.color = new Color(0.4f, 0.85f, 1f);
            shipGlow.range = 18f;
            shipGlow.intensity = 6f;
            shipGlow.shadows = LightShadows.None;
            landed = false;
        }

        void EndLanding()
        {
            if (landingShip == null) return;
            landingShip.transform.SetPositionAndRotation(shipRestPos, shipRestRot);
            if (shipColliders != null) foreach (var c in shipColliders) if (c != null) c.enabled = true;
            if (shipGlow != null) Destroy(shipGlow.gameObject);
        }

        bool landed;

        // flight path: from deep space, sweeping round to line up with the hangar mouth, then a slow hover-in and touchdown
        Vector3 LandingPoint(float s)
        {
            Vector3 hover = shipRestPos + Vector3.up * 1.8f;
            Vector3[] p =
            {
                new Vector3(-420f, 60f, -230f), new Vector3(-300f, 42f, -150f), new Vector3(-190f, 22f, -60f),
                new Vector3(-128f, 7f, -6f), new Vector3(-96f, hover.y + 0.6f, 0f), hover, hover + Vector3.right * 4f
            };
            int segs = p.Length - 3;
            float f = Mathf.Clamp01(s) * segs;
            int i = Mathf.Min(segs - 1, (int)f);
            float t = f - i;
            Vector3 a = p[i], b = p[i + 1], c = p[i + 2], d = p[i + 3];
            return 0.5f * (2f * b + (-a + c) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (-a + 3f * b - 3f * c + d) * t * t * t);
        }

        bool LandingPose(out Vector3 camPos, out Quaternion camRot)
        {
            camPos = default; camRot = Quaternion.identity;
            if (landingShip == null) return false;
            float u = TransitionProgress;
            const float flyEnd = 0.8f;
            Vector3 pos; Quaternion rot;
            if (u < flyEnd)
            {
                float k = u / flyEnd;
                float s = 1f - Mathf.Pow(1f - k, 1.6f);       // fast from space, slowing down as it reaches the bay
                pos = LandingPoint(s);
                Vector3 ahead = LandingPoint(Mathf.Min(1f, s + 0.01f)) - pos;
                Vector3 tangent = ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector3.right;
                Vector3 ahead2 = LandingPoint(Mathf.Min(1f, s + 0.04f)) - LandingPoint(Mathf.Min(1f, s + 0.03f));
                float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(tangent, Vector3.up), Vector3.ProjectOnPlane(ahead2, Vector3.up), Vector3.up);
                float bank = Mathf.Clamp(-turn * 9f, -28f, 28f) * (1f - k);
                // the ship's transform faces backwards (nose on -z), so it looks against its direction of travel
                Quaternion along = Quaternion.LookRotation(-tangent, Vector3.up);
                rot = Quaternion.Slerp(along * Quaternion.Euler(0f, 0f, bank), shipRestRot, Mathf.SmoothStep(0f, 1f, (k - 0.85f) / 0.15f));
            }
            else
            {
                float k = Mathf.SmoothStep(0f, 1f, (u - flyEnd) / (1f - flyEnd));
                Vector3 hover = shipRestPos + Vector3.up * 1.8f;
                pos = Vector3.Lerp(hover, shipRestPos, k) + Vector3.up * Mathf.Sin(Time.time * 3f) * 0.05f * (1f - k);
                rot = shipRestRot;
                if (k >= 0.995f && !landed) { landed = true; Sfx.Play(SfxId.Impact, 0.6f, 0.6f); }
            }
            landingShip.transform.SetPositionAndRotation(pos, rot);
            if (shipGlow != null) shipGlow.intensity = Mathf.Lerp(7f, 1.5f, u) * (0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 12f, 0f));

            if (u < CutAt)
            {
                // shot 1: chase camera behind and beside the ship, the station growing ahead
                float s = 1f - Mathf.Pow(1f - u / flyEnd, 1.6f);
                Vector3 dir = (LandingPoint(Mathf.Min(1f, s + 0.02f)) - pos).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                camPos = pos - dir * 30f + Vector3.up * 7f - side * 9f;
                camRot = Quaternion.LookRotation(pos + dir * 18f - camPos, Vector3.up);
            }
            else
            {
                // shot 2: from the side of the hangar mouth, watching it glide in and set down
                float k = Mathf.InverseLerp(CutAt, 1f, u);
                camPos = Vector3.Lerp(new Vector3(-108f, 8f, -22f), new Vector3(-93f, 5.5f, -15f), Mathf.SmoothStep(0f, 1f, k));
                Vector3 focus = Vector3.Lerp(pos, shipRestPos, 0.3f) + Vector3.up * 1.2f;
                camRot = Quaternion.LookRotation(focus - camPos, Vector3.up);
            }
            return true;
        }

        const float CutAt = 0.4f;

        void DrawStory(float w, float h)
        {
            UIKit.Fill(new Rect(0f, 0f, w, h), Color.black);
            // a quiet star field
            if (Event.current.type == EventType.Repaint)
            {
                var rng = new System.Random(7);
                for (int i = 0; i < 140; i++)
                {
                    float x = (float)rng.NextDouble() * w, y = (float)rng.NextDouble() * h, size = 1f + (float)rng.NextDouble() * 1.6f;
                    float tw = 0.35f + 0.65f * Mathf.PerlinNoise(i * 1.7f, Time.unscaledTime * 0.6f);
                    UIKit.Fill(new Rect(x, y, size, size), new Color(0.8f, 0.85f, 1f, tw * 0.7f));
                }
            }
            float age = Time.unscaledTime - phaseStart;
            int current = Mathf.Min(StoryLines.Length - 1, (int)(age / StoryLineTime));
            float lineAge = age - current * StoryLineTime;
            bool done = age >= StoryLines.Length * StoryLineTime - 0.8f;
            int size2 = Mathf.RoundToInt(Mathf.Clamp(w / 38f, 18f, 26f));
            float boxW = Mathf.Min(w - 48f, 760f);
            var storyBox = new Rect((w - boxW) * 0.5f, h * 0.25f, boxW, h * 0.5f);
            float fadeIn = Mathf.Clamp01(lineAge / 0.6f);
            float fadeOut = current == StoryLines.Length - 1 ? 1f : Mathf.Clamp01((StoryLineTime - lineAge) / 0.4f);
            StoryText(storyBox, StoryLines[current], size2, fadeIn * fadeOut);

            bool touch = ControlWords.Touch;
            var button = new Rect(w - 210f, h - 78f, 180f, 48f);
            if (done)
            {
                if (MenuStyle.Button(button, touch ? "Start" : "Start · Enter", primary: true)) FinishTransition();
            }
            else
            {
                var skip = new Rect(w - 190f, h - 64f, 160f, 30f);
                MenuStyle.Text(skip, touch ? "Skip Intro" : "Skip Intro · Space", UIKit.Face.Heavy, 14, new Color(0.85f, 0.88f, 0.95f, 0.8f), 0.04f, TextAnchor.MiddleRight);
                if (Event.current.type == EventType.MouseDown && skip.Contains(Event.current.mousePosition)) { Event.current.Use(); FinishTransition(); }
            }
        }

        static void StoryText(Rect r, string line, int size, float alpha)
        {
            if (alpha <= 0.01f) return;
            string hex = ColorUtility.ToHtmlStringRGBA(new Color(1f, 0.62f, 0.24f, alpha));
            string text = line.Replace("{", "<color=#" + hex + ">").Replace("}", "</color>");
            var style = UIKit.Style(UIKit.Face.Body, size, new Color(0.93f, 0.95f, 1f, alpha), TextAnchor.MiddleCenter, true);
            UIKit.Text(r, text, style);
        }

        float TransitionProgress => Mathf.InverseLerp(phaseStart, phaseUntil, Time.unscaledTime);

        public bool TryGetCinematicPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (!ready) return false;
            float t = Mathf.SmoothStep(0f, 1f, TransitionProgress);
            if (phase == Phase.LockerReveal && lockerCamera != null && Current.locker != null)
            {
                var focus = Current.locker.transform.position + Vector3.up * 1.15f;
                position = Vector3.Lerp(lockerCamera.position, Vector3.Lerp(lockerCamera.position, focus, 0.32f), t);
                rotation = Quaternion.LookRotation(focus - position, Vector3.up);
                return true;
            }

            if (phase == Phase.Story) return false;
            if (phase == Phase.Docking && landingShip != null) return LandingPose(out position, out rotation);
            bool docking = phase == Phase.Docking;
            if ((!docking && phase != Phase.Departure) || rocketVisual == null || !rocketVisual.gameObject.activeSelf)
                return false;
            var from = docking ? dockApproach.position : dockedRocket.position;
            var to = docking ? dockedRocket.position : departureEnd.position;
            rocketVisual.SetPositionAndRotation(Vector3.Lerp(from, to, t), Quaternion.LookRotation(to - from, Vector3.up));
            Vector3 midpoint = Vector3.Lerp(rocketVisual.position, dockedRocket.position, 0.24f);
            position = Vector3.Lerp(dockCamera.position + (from - dockedRocket.position) * 0.56f,
                dockCamera.position + (to - dockedRocket.position) * 0.48f, t);
            rotation = Quaternion.LookRotation(midpoint - position, Vector3.up);
            return true;
        }

        void ConfigureZones(Ch2Marker[] markers)
        {
            for (int i = 0; i < zones.Length; i++)
            {
                int number = i + 1;
                var zone = zones[i];
                var local = markers.Where(marker => marker.Level == number).ToArray();
                zone.keypad = local.FirstOrDefault(marker => marker.Type == "keypad");
                zone.locker = local.FirstOrDefault(marker => marker.Type == "missile_locker");
                var spawns = local.Where(marker => marker.Type == "contestant_spawn" && (number != 4 || marker.transform.position.z > -12f)).OrderBy(_ => random.Next()).ToArray();
                var contestants = local.Where(marker => marker.Type == "contestant")
                    .Select(marker => GetEnemy(marker, 75f + Mathf.Max(0, number - 2) * 10f)).ToArray();
                for (int index = 0; index < Mathf.Min(contestants.Length, spawns.Length); index++)
                    contestants[index].transform.SetPositionAndRotation(spawns[index].transform.position, spawns[index].transform.rotation);
                if (number >= 2)
                {
                    for (int index = 0; index < contestants.Length; index++)
                    {
                        var model = index % 4 == 0 ? trackSentry : index % 4 == 1 ? hoverSkimmer : null;
                        if (model != null) contestants[index].ReplaceVisual(model, RobotMaterial);
                    }
                }
                zone.enemies.AddRange(contestants);
                zone.enemies.AddRange(local.Where(marker => marker.Type == "drone" || marker.Type == "boss_model")
                    .Select(marker => GetEnemy(marker, marker.Type == "drone" ? 60f : number == 6 ? 400f : number == 4 ? 240f : 180f)));

                Ch2Enemy captain = number == 6 ? zone.enemies.FirstOrDefault(enemy => enemy.name.Contains("CaptainZero")) : null;
                foreach (var enemy in contestants.OrderBy(_ => random.Next()).Take(CodeLengths[i] - (captain != null ? 1 : 0)))
                    AssignDigit(enemy);
                if (captain != null) AssignDigit(captain);
                foreach (var enemy in zone.enemies)
                {
                    var marker = enemy.GetComponent<Ch2Marker>();
                    enemy.Configure(this, player, number, marker.Type, captain == enemy);
                    enemy.Died += OnEnemyDied;
                }
                if (zone.keypad == null || zone.locker == null || zone.enemies.Count(enemy => enemy.isCodeCarrier) != CodeLengths[i])
                    Debug.LogError($"Chapter 2, zone {number}: missing keypad, locker or code carriers.", this);
            }
        }

        Material RobotMaterial(string name)
        {
            if (robotMaterials.TryGetValue(name, out var existing)) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            var color = name switch
            {
                "Station_Azure" => new Color(0.09f, 0.38f, 0.67f),
                "Station_Amber" => new Color(0.79f, 0.38f, 0.10f),
                "Station_Titanium" => new Color(0.4f, 0.49f, 0.56f),
                "Station_Treads" => new Color(0.06f, 0.07f, 0.08f),
                "Station_OpticCyan" => new Color(0.03f, 0.95f, 1f),
                "Station_OpticAmber" => new Color(1f, 0.25f, 0.03f),
                _ => new Color(0.07f, 0.15f, 0.23f)
            };
            var material = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", name == "Station_Treads" ? 0.06f : 0.42f);
            material.SetFloat("_Smoothness", 0.46f);
            if (name.StartsWith("Station_Optic", StringComparison.Ordinal))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 1.8f);
            }
            robotMaterials.Add(name, material);
            return material;
        }

        static Ch2Enemy GetEnemy(Ch2Marker marker, float health)
        {
            if (!marker.TryGetComponent(out Ch2Enemy enemy)) enemy = marker.gameObject.AddComponent<Ch2Enemy>();
            enemy.ResetHealth(health);
            return enemy;
        }

        void AssignDigit(Ch2Enemy enemy)
        {
            enemy.isCodeCarrier = true;
            enemy.codeDigit = random.Next(10);
        }

        void SpawnHallwayRobot()
        {
            if (trackSentry == null) return;
            var guard = new GameObject("Airlock sentry");
            guard.transform.SetPositionAndRotation(new Vector3(-32f, 0.02f, 0.9f), Quaternion.LookRotation(Vector3.left));
            hallwayRobot = guard.AddComponent<Ch2Enemy>();
            hallwayRobot.ResetHealth(65f);
            hallwayRobot.ReplaceVisual(trackSentry, RobotMaterial);
            hallwayRobot.Configure(this, player, 1, "contestant", false);
            hallwayRobot.Died += OnEnemyDied;
            zones[0].enemies.Add(hallwayRobot);
        }

        void ConfigureDoors(IEnumerable<Ch2Marker> markers)
        {
            var parts = markers.Where(marker => marker.name.StartsWith("Door_", StringComparison.Ordinal) && marker.Get("slide_axis") != "").ToArray();
            var initialPositions = parts.ToDictionary(part => part, part => part.transform.position);
            foreach (var marker in parts)
            {
                if (!int.TryParse(marker.name.Split('_')[1], out int id)) continue;
                var sibling = parts.FirstOrDefault(other => other != marker && other.name.StartsWith($"Door_{id:00}_", StringComparison.Ordinal));
                if (sibling == null) continue;
                var position = marker.transform.position;
                // The imported pivot sits at the inner edge of each retracted panel.
                var closed = (position + initialPositions[sibling]) * 0.5f;
                marker.transform.position = closed;
                doors.Add(new DoorLeaf
                {
                    id = id, transform = marker.transform, closed = closed, open = position,
                    colliders = marker.GetComponentsInChildren<Collider>()
                });
            }
        }

        void ConfigureHazards(IEnumerable<Ch2Marker> markers)
        {
            foreach (var marker in markers)
            {
                if (marker.Type == "hazard") hazards.Add(marker);
                if (marker.Type != "gravity_zone") continue;
                var field = marker.gameObject.AddComponent<GravityZone>();
                field.size = Vector3.one * 2f;
                field.controllable = false;
                field.zoneName = marker.Get("mode") == "flip" ? "Gravity flip" : "Zero gravity";
                // GDD hazard: the room's gravity fails on a timer, with a warning before each switch
                bool flip = marker.Get("mode") == "flip";
                var hazardMode = flip ? GravityMode.Up : GravityMode.Zero;
                field.autoCycle = true;
                // the timer starts at the end of slot 0, so the room opens on normal gravity
                field.autoSequence = new[] { hazardMode, GravityMode.Down };
                field.autoDurations = flip ? new[] { 3.5f, 5.5f } : new[] { 4.5f, 5f };
                field.autoWarning = 1.5f;
                field.SetMode(GravityMode.Down, false);
            }
        }

        void ConfigureCheckpoints(IEnumerable<Ch2Marker> markers)
        {
            var ordered = markers.Where(marker => marker.Type == "checkpoint")
                .OrderBy(marker => marker.Level).ThenBy(marker => CheckpointOrder(marker.Kind)).ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                var marker = ordered[i];
                if (!marker.TryGetComponent(out Checkpoint point)) continue;
                point.section = i + 1;
                point.isStart = false;
                point.label = ZoneNames[marker.Level - 1] + " checkpoint";
                point.spawnOffsets = new[] { Vector3.up * 1.05f };
                checkpoints.Add(point);
            }
        }

        static int CheckpointOrder(string kind) => kind switch
        {
            "level_start" => 0, "before_boss" => 2, "boss_half_health" => 3, "before_locker" => 4, _ => 1
        };

        void UpdateCheckpoint()
        {
            foreach (var point in checkpoints)
            {
                var marker = point.GetComponent<Ch2Marker>();
                bool allowed = marker.Level == level + 1;
                if (marker.Kind == "before_locker") allowed &= Remaining == 0;
                if (marker.Kind == "boss_half_health")
                    allowed &= Current.enemies.Any(enemy => enemy.IsCaptain && enemy.Health <= enemy.maxHealth * 0.5f);
                if (point.enabled != allowed)
                {
                    point.enabled = allowed;
                    point.GetComponent<Collider>().enabled = allowed;
                }
            }
            var active = Checkpoint.ActiveFor(0);
            if (active == null || checkpoint == active) return;
            checkpoint = active;
            health = Mathf.Min(MaxHealth, health + 45f);
            gun.EnsureAmmo(60);
        }

        public bool CanFight(int number) => CombatActive && PowerOn && number >= 1 && number <= zones.Length;
        public bool CaptainUnlocked => zones[^1].enemies.All(enemy => enemy.IsCaptain || enemy.Dead);

        void OnEnemyDied(Ch2Enemy enemy)
        {
            int defeatedZone = enemy.Encounter - 1;
            var zone = zones[defeatedZone];
            if (enemy.isCodeCarrier)
            {
                zone.digits.Add(enemy.codeDigit);
                if (defeatedZone == level) digitFlash = Time.unscaledTime + 0.5f;
                Sfx.Play(SfxId.Success, 0.55f, 1.2f);
            }
            if (gun.Reserve + gun.Ammo < 60 || random.Next(100) < 55)
                ammoDrops.Add(SpawnAmmoCell(enemy.BodyCenter));
            if (!suppliesHinted)
            {
                // taught once, at the first kill: where more ammo and health come from
                suppliesHinted = true;
                Notify("Walk over ammo cells and health packs to collect them.");
                noticeUntil = Time.unscaledTime + 6.5f;
            }
            if (defeatedZone == level && Remaining == 0)
            {
                if (PowerOn)
                {
                    bool door = zone.gate != null;
                    Notify(door ? "Room clear. Enter the collected code at the door terminal." : "Room clear. Enter the collected code at the locker.");
                    ShowTitle("ROOM CLEAR", door ? "ENTER THE CODE AT THE DOOR TERMINAL" : "ENTER THE CODE AT THE LOCKER");
                }
                else
                {
                    Notify("Room clear. Turn on the generator to unlock the door.");
                    ShowTitle("ROOM CLEAR", "TURN ON THE GENERATOR");
                }
                gun.EnsureAmmo(25);
            }
        }

        readonly List<(Vector3 from, float time)> hitMarks = new List<(Vector3, float)>();
        static Texture2D hitArc, damageEdge;
        float damageFlashUntil;
        bool absorbedHit;

        void DrawDamageEdge(float w, float h)
        {
            float fade = Mathf.Clamp01((damageFlashUntil - Time.time) / 0.46f);
            if (fade <= 0f) return;
            if (damageEdge == null)
            {
                const int n = 96;
                damageEdge = new Texture2D(n, n, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) * 2 / n - 1, v = (y + 0.5f) * 2 / n - 1;
                    float edge = Mathf.Clamp01(u*u*u*u + v*v*v*v);
                    damageEdge.SetPixel(x, y, new Color(1, 1, 1, edge * edge));
                }
                damageEdge.Apply(false, true);
            }
            var saved = GUI.color;
            GUI.color = absorbedHit ? new Color(0.18f, 0.86f, 1f, 0.48f * fade)
                : new Color(1f, 0.09f, 0.03f, 0.68f * fade);
            GUI.DrawTexture(new Rect(0, 0, w, h), damageEdge);
            GUI.color = saved;
        }
        const float HitMarkLife = 1.3f;

        public void Hurt(float amount, Vector3? from = null)
        {
            if (!CombatActive || !player.CanBeHurt) return;
            // every hit gets a direction marker, even inside the short invulnerability window
            if (from.HasValue)
            {
                hitMarks.RemoveAll(m => Time.time - m.time > HitMarkLife || (m.from - from.Value).sqrMagnitude < 1f);
                hitMarks.Add((from.Value, Time.time));
                Ch2Audio.Play(Ch2Sound.ImpactBot, 0.75f);   // every bolt that lands is heard
            }
            if (Time.time < damageUntil) return;
            damageUntil = Time.time + 0.27f;
            damageFlashUntil = Time.time + 0.46f;
            absorbedHit = false;
            if (shield != null && shield.Up)
            {
                amount = shield.Absorb(amount);
                absorbedHit = amount <= 0f;
                if (amount <= 0f) return;
            }
            var view = Camera.main != null ? Camera.main.GetComponent<Ch2FirstPersonCamera>() : null;
            if (view != null) { view.Shake(Mathf.Clamp(amount / 25f, 0.25f, 0.8f)); view.AddRecoil(UnityEngine.Random.Range(-1.2f, 1.2f), UnityEngine.Random.Range(-1.5f, 1.5f)); }
            if (!from.HasValue) Ch2Audio.Play(Ch2Sound.ImpactBot, 0.55f);
            health = Mathf.Max(0f, health - amount);
            Sfx.Play(SfxId.Hit, 0.5f);
            if (health <= 0f) player.Respawn();
        }

        void OnRespawned(PlayerController who)
        {
            health = MaxHealth;
            hitMarks.Clear();
            damageUntil = damageFlashUntil = 0f;
            gun.EnsureAmmo(65);
            Notify("Checkpoint restored. Defeated enemies and digits are saved.");
        }

        void Update()
        {
            if (!ready || !Playing) return;
            if (CinematicActive && phase != Phase.Complete)
            {
                player.InputEnabled = false;
                if (phase == Phase.Docking && TransitionProgress > 0.76f) UpdateDoors();
                if (phase == Phase.LockerReveal)
                {
                    float lift = Mathf.SmoothStep(0f, 1.55f, TransitionProgress * 1.8f);
                    foreach (var (panel, start) in revealPanels) panel.position = start + Vector3.up * lift;
                }
                if (Time.unscaledTime >= phaseUntil || PlayerKeys.Pressed(Key.Space) || PlayerKeys.Pressed(Key.Enter) || PlayerKeys.Pressed(Key.NumpadEnter)) FinishTransition();
                return;
            }
            if (phase == Phase.Keypad) { ReadKeypad(); return; }
            if (showControls)
            {
                player.InputEnabled = false;
                if (PlayerKeys.Pressed(Key.Enter) || PlayerKeys.Pressed(Key.Space) || PlayerKeys.Pressed(Key.NumpadEnter)) CloseControls();
                return;
            }
            if (phase == Phase.Complete) return;

            UpdateCheckpoint();
            UpdateDoors();
            if (phase == Phase.Extract)
            {
                if ((player.transform.position - extraction).sqrMagnitude < 16f) StartDeparture();
                return;
            }
            if (phase == Phase.Locker)
            {
                UpdateGates();
                UpdateSupplies();
                if ((NearCode(InteractionRange) || Near(Current.locker, InteractionRange)) && PlayerKeys.Pressed(Key.E)) ClaimLocker();
                else if (PlayerKeys.Pressed(Key.E)) shield.Toggle();
                return;
            }

            if (tutorial != null && !tutorial.Done) tutorial.Update();
            UpdateSupplies();
            UpdateGates();
            if (announceAfter != null && player.transform.position.x > announceAfter.transform.position.x + 1f)
            {
                announceAfter = null;
                ShowTitle(ZoneNames[level].ToUpperInvariant(), $"ROOM {RoomNumber} · {Current.enemies.Count} ROBOTS");
            }
            if (PlayerKeys.Pressed(Key.E) && !InteractAvailable) shield.Toggle();
            if (Time.time >= nextHazardTick)
            {
                nextHazardTick = Time.time + 0.25f;
                foreach (var hazard in hazards)
                {
                    if (hazard.Level != level + 1) continue;
                    var p = hazard.transform.InverseTransformPoint(player.transform.position);
                    if (Mathf.Abs(p.x) <= 1f && Mathf.Abs(p.y) <= 1f && Mathf.Abs(p.z) <= 1f)
                    {
                        if (hazard.Kind.Contains("leak"))
                            player.GetComponent<Rigidbody>().AddForce((hazard.transform.position - player.transform.position).normalized * 5f, ForceMode.VelocityChange);
                        Hurt(hazard.Kind.Contains("leak") ? 9f : 13f);
                    }
                }
            }
            if (!NearCode(InteractionRange)) keypadDismissed = false;
            if (CanEnterCode && NearCode(InteractionRange) && (!keypadDismissed || PlayerKeys.Pressed(Key.E)))
            {
                phase = Phase.Keypad;
                player.InputEnabled = false;
                entry = "";
            }
        }

        /// <summary>Each hall's exit doorway gets a laser fence and a code terminal on the hall side.</summary>
        void BuildGates()
        {
            for (int i = 0; i < zones.Length; i++)
            {
                zones[i].codePoint = zones[i].keypad != null ? zones[i].keypad.transform : null;
                if (i < level || i >= ExitDoorX.Length) continue;
                float x = ExitDoorX[i];
                // inside the 12 m connecting corridor: terminal against its side wall, lasers just past it
                var gate = Ch2LaserGate.Build(new Vector3(x + 3.4f, 0f, 0f), Vector3.forward, 6f, 2.85f,
                    new Vector3(x + 1.5f, 0f, -2.55f), Vector3.forward);
                gate.name = "Laser gate · " + ZoneNames[i];
                zones[i].gate = gate;
                zones[i].codePoint = gate.terminal;
            }
        }

        void BuildCover(Ch2Marker[] markers)
        {
            var avoid = new List<Vector3>();
            foreach (var m in markers)
            {
                string t = m.Type;
                if (t == "keypad" || t == "missile_locker" || t == "checkpoint" || t == "player_start" || t == "pickup_art"
                    || t == "contestant_spawn" || t == "contestant" || t == "drone" || t == "boss_model" || t == "hazard")
                    avoid.Add(m.transform.position);
            }
            foreach (var z in zones) if (z.codePoint != null) avoid.Add(z.codePoint.position);
            if (generator != null) avoid.Add(generator.transform.position);
            avoid.Add(new Vector3(-32f, 0f, 0.9f));
            avoid.Add(new Vector3(0f, 0f, 0f));
            float controlEnd = 212f + (Physics.Raycast(new Vector3(213f, 1.2f, 0f), Vector3.right, out var hit, 80f, ~(1 << 2)) ? hit.distance : 40f);
            var halls = new[]
            {
                new Vector2(-36f, 40.4f), new Vector2(52f, 80f), new Vector2(92f, 122f),
                new Vector2(134f, 162f), new Vector2(174f, 200f), new Vector2(212f, controlEnd)
            };
            int count = Ch2Cover.Populate(halls, avoid, new[] { -40.4f, 40.4f, 52f, 80f, 92f, 122f, 134f, 162f, 174f, 200f, 212f });
            Debug.Log($"Chapter 2: placed {count} cover props.");
        }

        bool NearCode(float range) => Current.codePoint != null && (player.transform.position - Current.codePoint.position).sqrMagnitude <= range * range;

        /// <summary>Something E would use right now (so E does not toggle the shield).</summary>
        public void ToggleShield()
        {
            if (CombatActive && shield != null) shield.Toggle();
        }

        bool InteractAvailable =>
            (generator != null && generator.PlayerNear && !generator.Restored)
            || (NearCode(InteractionRange) && (CanEnterCode || phase == Phase.Locker))
            || (phase == Phase.Locker && Near(Current.locker, InteractionRange));

        void UpdateGates()
        {
            foreach (var zone in zones)
            {
                var gate = zone.gate;
                if (gate == null || gate.IsOpen || !gate.Touching(player.transform.position + Vector3.up, 0.45f)) continue;
                if (Time.time < nextGateBurn) continue;
                nextGateBurn = Time.time + 0.35f;
                var body = player.GetComponent<Rigidbody>();
                body.AddForce(gate.PushDirection(player.transform.position) * 7f + Vector3.up * 2f, ForceMode.VelocityChange);
                Ch2Fx.Impact(player.transform.position + Vector3.up, gate.PushDirection(player.transform.position), new Color(1f, 0.1f, 0.05f), true, 1f);
                Hurt(8f);
            }
        }

        bool CanEnterCode => Remaining == 0 && Current.digits.Count == CodeLengths[level] && PowerOn;
        bool PowerOn => level > 0 || generator == null || generator.Restored;
        Ch2ZoneMood mood;
        Ch2Generator generator;
        string titleText, titleSub;
        float titleStart = -100f;

        /// <summary>Big centred title card (spaced capitals + subtitle) that fades in and out.</summary>
        void ShowTitle(string title, string sub)
        {
            titleText = title;
            titleSub = sub;
            titleStart = Time.unscaledTime;
        }

        public void OnPowerRestored(Vector3 at)
        {
            if (mood != null) mood.RestorePower(at);
            ShowTitle("DOOR UNLOCKED", "GENERATOR ON · THE AIRLOCK IS OPEN");
            tutorial = null;
            Notify("Shoot during the orange charge to interrupt a robot.");
        }

        void DrawTitleCard(float w, float h)
        {
            float age = Time.unscaledTime - titleStart;
            const float life = 3.2f;
            if (age < 0f || age > life || string.IsNullOrEmpty(titleText)) return;
            float a = Mathf.Clamp01(age / 0.25f) * Mathf.Clamp01((life - age) / 0.6f);
            float spread = Mathf.Lerp(0.42f, 0.3f, Mathf.SmoothStep(0f, 1f, age / life)); // letters slowly close up
            var rect = new Rect(0f, h * 0.26f, w, 70f);
            var shadow = new Color(0.02f, 0.06f, 0.1f, 0.7f * a);
            MenuStyle.Text(new Rect(rect.x + 3f, rect.y + 4f, rect.width, rect.height), titleText, UIKit.Face.Display, 52, shadow, spread);
            MenuStyle.Text(rect, titleText, UIKit.Face.Display, 52, new Color(MenuStyle.Ink.r, MenuStyle.Ink.g, MenuStyle.Ink.b, a), spread);
            var line = new Rect(w * 0.5f - 130f * a, rect.yMax + 4f, 260f * a, 2f);
            UIKit.Fill(line, new Color(0.93f, 0.65f, 0.31f, 0.9f * a));
            MenuStyle.Text(new Rect(0f, rect.yMax + 12f, w, 20f), titleSub, UIKit.Face.Heavy, 14, new Color(0.93f, 0.65f, 0.31f, a), 0.22f);
        }
        bool Near(Ch2Marker marker, float range) => marker != null && (player.transform.position - marker.transform.position).sqrMagnitude <= range * range;

        void UpdateDoors(bool immediate = false)
        {
            foreach (var door in doors)
            {
                bool open = door.id <= level * 2 + (level < ExitDoorX.Length ? 1 : 0) && (door.id != 0 || PowerOn);
                var target = open ? door.open : door.closed;
                door.transform.position = immediate ? target : Vector3.MoveTowards(door.transform.position, target, Time.deltaTime * 5f);
                foreach (var collider in door.colliders) collider.enabled = !open || (door.transform.position - door.open).sqrMagnitude > 0.05f;
            }
        }

        (Vector3, Transform) SpawnAmmoCell(Vector3 from)
        {
            var pos = from;
            if (Physics.Raycast(from + Vector3.up * 0.5f, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                pos = hit.point + Vector3.up * 0.55f;
            var root = new GameObject("Ammo cell").transform;
            root.position = pos;
            var prefab = Resources.Load<GameObject>("Ch2Props/CoverCell");
            if (prefab != null)
            {
                var model = Instantiate(prefab, root);
                model.transform.localPosition = Vector3.down * 0.22f;
                model.transform.localScale = Vector3.one * 0.38f;
                foreach (var c in model.GetComponentsInChildren<Collider>()) Destroy(c);
            }
            var glow = Ch2Fx.GlowQuad(root, new Color(0.3f, 0.9f, 1f), 2.4f, 0.9f);
            glow.name = "Glow";
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.type = LightType.Point;
            light.color = new Color(0.35f, 0.9f, 1f);
            light.range = 3f;
            light.intensity = 1.6f;
            return (pos, root);
        }

        void UpdateSupplies()
        {
            var cam = Camera.main;
            for (int i = ammoDrops.Count - 1; i >= 0; i--)
            {
                var (pos, visual) = ammoDrops[i];
                if (visual != null)
                {
                    visual.position = pos + Vector3.up * (0.08f * Mathf.Sin(Time.time * 2.5f + i));
                    visual.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
                    var g = visual.Find("Glow");
                    if (g != null && cam != null) g.rotation = Quaternion.LookRotation(g.position - cam.transform.position);
                }
                if ((pos - player.transform.position - Vector3.up * 0.6f).sqrMagnitude > 2.6f) continue;
                ammoDrops.RemoveAt(i);
                if (visual != null) Destroy(visual.gameObject);
                gun.AddAmmo(30);
                Ch2Audio.Play(Ch2Sound.MagIn, 0.7f);
                Notify("Ammo cell +30");
            }
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                var pickup = pickups[i];
                if (!Near(pickup, 1.55f)) continue;
                if (pickup.Kind == "health")
                {
                    if (health >= MaxHealth) continue;
                    health = Mathf.Min(MaxHealth, health + 50f);
                    Notify("Health restored");
                }
                else { gun.AddAmmo(40); Notify("Ammo +40"); }
                pickups.RemoveAt(i);
                pickup.gameObject.SetActive(false);
            }
        }

        void ReadKeypad()
        {
            if (closeKeypad || PlayerKeys.Pressed(Key.Escape))
            {
                closeKeypad = false;
                keypadDismissed = true;
                phase = Phase.Fight;
                player.InputEnabled = true;
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard == null || Time.unscaledTime < retryAt) return;
            for (int i = 0; i < 10; i++)
            {
                Key main = i == 0 ? Key.Digit0 : Key.Digit1 + (i - 1);
                Key pad = i == 0 ? Key.Numpad0 : Key.Numpad1 + (i - 1);
                if (keyboard[main].wasPressedThisFrame || keyboard[pad].wasPressedThisFrame) AppendDigit(i);
            }
            if (keyboard.backspaceKey.wasPressedThisFrame && entry.Length > 0) entry = entry[..^1];
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) SubmitCode();
        }

        void AppendDigit(int digit)
        {
            if (Time.unscaledTime >= retryAt && entry.Length < CodeLengths[level]) entry += (char)('0' + digit);
        }

        void SubmitCode()
        {
            if (Time.unscaledTime < retryAt) return;
            string code = string.Concat(Current.digits);
            if (entry.Length != CodeLengths[level]) { Notify("Enter the full code."); return; }
            if (entry != code)
            {
                attempts++;
                retryAt = Time.unscaledTime + (attempts % 3 == 0 ? 4f : 0.55f);
                entry = "";
                Notify("Incorrect code");
                Sfx.Play(SfxId.Denied, 0.65f);
                return;
            }

            if (Current.gate != null)
            {
                // door code: the lasers drop and the next hall opens straight away
                var gate = Current.gate;
                gate.Open();
                gun.EnsureAmmo(95);
                Sfx.Play(SfxId.Success);
                player.InputEnabled = true;
                UpdateLockerMesh(Current.locker, true);
                ClaimLocker();
                ShowTitle("ACCESS GRANTED", "LASERS DOWN · " + ZoneNames[level].ToUpperInvariant() + " AHEAD");
                Notify("Lasers down. " + ZoneNames[level] + " is open.");
                announceAfter = gate;
                return;
            }
            if (level == 5) BeginTransition(Phase.LockerReveal, 3f);
            else
            {
                phase = Phase.Locker;
                player.InputEnabled = true;
            }
            gun.EnsureAmmo(level == 5 ? 60 : 95);
            UpdateLockerMesh(Current.locker, true);
            Sfx.Play(SfxId.Success);
            Notify(level == 5 ? "Missile unlocked." : "Locker open and lasers down. Grab the locker or move on.");
        }

        void UpdateLockerMesh(Ch2Marker locker, bool opening)
        {
            if (locker == null) return;
            foreach (var renderer in locker.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                    continue;
                var mesh = filter.sharedMesh;
                if (!lockerMeshes.Contains(mesh))
                {
                    mesh = Instantiate(mesh);
                    filter.sharedMesh = mesh;
                    lockerMeshes.Add(mesh);
                }
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < Mathf.Min(materials.Length, mesh.subMeshCount); slot++)
                {
                    if (materials[slot] == null) continue;
                    string name = materials[slot].name;
                    bool remove = opening ? name.Contains("Locker_Red") || name.Contains("Glass") : name.Contains("Missile");
                    if (!remove) continue;
                    if (phase == Phase.LockerReveal && opening && mesh.GetIndexCount(slot) > 0)
                        AddRevealPanel(filter.transform, mesh, materials[slot], slot);
                    mesh.SetTriangles(Array.Empty<int>(), slot, false);
                }
            }
        }

        void AddRevealPanel(Transform source, Mesh sourceMesh, Material material, int slot)
        {
            var mesh = Instantiate(sourceMesh);
            mesh.subMeshCount = 1;
            mesh.SetTriangles(sourceMesh.GetTriangles(slot), 0, false);
            lockerMeshes.Add(mesh);
            var panel = new GameObject("Locker sliding panel");
            panel.transform.SetParent(source, false);
            panel.AddComponent<MeshFilter>().sharedMesh = mesh;
            panel.AddComponent<MeshRenderer>().sharedMaterial = material;
            revealPanels.Add((panel.transform, panel.transform.position));
        }

        void ClaimLocker()
        {
            UpdateLockerMesh(Current.locker, false);
            if (level == zones.Length - 1)
            {
                phase = Phase.Extract;
                Notify("Missile secured. Return to the rocket through the station.");
                ShowTitle("MISSILE SECURED", "RETURN TO THE ROCKET");
                return;
            }
            level++;
            GameFlow.EnterRoom(RoomNumber);
            entry = "";
            attempts = 0;
            retryAt = 0;
            keypadDismissed = false;
            phase = Phase.Fight;
            Notify(ZoneNames[level] + " is open.");
            ShowTitle(ZoneNames[level].ToUpperInvariant(), $"ROOM {RoomNumber} · {Current.enemies.Count} ROBOTS");
        }

        void StartDeparture()
        {
            BeginTransition(Phase.Departure, 7f);
            Sfx.Play(SfxId.Whoosh, 0.6f, 0.8f);
        }

        void FinishTransition()
        {
            if (rocketVisual != null) rocketVisual.gameObject.SetActive(false);
            if (phase == Phase.LockerReveal)
            {
                foreach (var (panel, _) in revealPanels) Destroy(panel.gameObject);
                revealPanels.Clear();
                phase = Phase.Locker;
                player.InputEnabled = true;
                return;
            }
            if (phase == Phase.Story)
            {
                BeginTransition(Phase.Docking, LandingTime);
                return;
            }
            if (phase == Phase.Docking)
            {
                EndLanding();
                phase = Phase.Fight;
                showControls = true;
                CloseControls();       // straight into play: the controls are taught one at a time (Ch2Tutorial)
                tutorial = new Ch2Tutorial(player, gun, shield);
            }
            else phase = Phase.Complete;
        }

        bool showControls;

        void CloseControls()
        {
            if (!showControls) return;
            showControls = false;
            player.InputEnabled = true;
            Sfx.Play(SfxId.Success, 0.5f, 1.3f);
            ShowTitle("DOCKING BAY", "THE DOOR IS LOCKED · TURN ON THE GENERATOR");
        }

        /// <summary>Start-of-chapter controls card, in the menu panel style.</summary>
        void DrawControls(float w, float h)
        {
            MenuStyle.Backdrop(new Rect(0f, 0f, w, h));
            bool touch = ControlWords.Touch;
            var rows = touch
                ? new[] { ("STICK", "Move"), ("DRAG", "Look around"), ("FIRE", "Shoot (hold)"), ("AIM", "Aim through the sight"), ("R", "Reload"), ("JUMP", "Jump"), ("SHIELD", "Toggle shield"), ("LIGHT", "Toggle torch") }
                : new[] { ("W A S D", "Move"), ("MOUSE", "Look around"), ("LEFT CLICK / F", "Shoot (hold)"), ("RIGHT CLICK", "Aim through the sight"), ("R", "Reload"),
                          ("SPACE", "Jump"), ("E", "Shield on / off · use consoles and keypads"), ("Q", "Gun torch on / off") };
            float pw = Mathf.Min(w - 40f, 560f), ph = 182f + rows.Length * 34f;
            var panel = new Rect((w - pw) * 0.5f, (h - ph) * 0.5f, pw, ph);
            MenuStyle.Panel(panel);
            MenuStyle.Text(new Rect(panel.x, panel.y + 22f, pw, 16f), "CHAPTER 2 · THE STATION", UIKit.Face.Heavy, 12, MenuStyle.Kicker, 0.14f);
            MenuStyle.DialogTitle(new Rect(panel.x, panel.y + 40f, pw, 34f), "CONTROLS", 26);
            float y = panel.y + 96f, keyX = panel.x + 40f, descX = panel.x + pw * 0.44f;
            foreach (var (keys, what) in rows)
            {
                float x = keyX;
                foreach (var k in keys.Split(new[] { " / " }, StringSplitOptions.None))
                {
                    if (x > keyX) { MenuStyle.Text(new Rect(x, y - 10f, 18f, 20f), "/", UIKit.Face.Heavy, 12, MenuStyle.Muted); x += 18f; }
                    if (k == "W A S D")
                        foreach (var letter in k.Split(' ')) x += MenuStyle.Key(x, y, letter) + 4f;
                    else x += MenuStyle.Key(x, y, k) + 4f;
                }
                MenuStyle.Text(new Rect(descX, y - 10f, pw - (descX - panel.x) - 30f, 20f), what, UIKit.Face.Heavy, 13, MenuStyle.Ink, 0.02f, TextAnchor.MiddleLeft);
                y += 34f;
            }
            MenuStyle.Text(new Rect(panel.x, y - 9f, pw, 22f), "Hit charging robots to interrupt their burst. Bosses take extra damage.", UIKit.Face.Heavy, 13, MenuStyle.Focus);
            var go = new Rect(panel.x + (pw - 220f) * 0.5f, panel.yMax - 62f, 220f, 44f);
            if (MenuStyle.Button(go, touch ? "Start" : "Start · Enter", primary: true)) CloseControls();
        }

        Ch2Tutorial tutorial;
        bool suppliesHinted;

        /// <summary>What to do right now, in plain words (right side, under the door code).</summary>
        string ObjectiveText(out string title)
        {
            bool touch = ControlWords.Touch;
            title = "OBJECTIVE";
            if (PowerOn && hallwayRobot != null && !hallwayRobot.Dead)
            {
                title = "FIRST CONTACT";
                return touch ? "Tap AIM, centre the sight on the sentry and hold FIRE. Hit it while it charges to stop its attack."
                    : "Hold right click to aim. Centre the sight on the sentry and hold left click to fire. Shoot during the orange charge to interrupt it.";
            }
            if (tutorial != null && !tutorial.Done && (generator == null || !generator.PlayerNear)) { title = "LEARN THE CONTROLS"; return "Follow the steps in the middle of the screen. Then turn on the generator."; }
            if (phase == Phase.Extract) return "You have the missile! Run back through the station to the rocket in the hangar.";
            if (phase == Phase.Locker && level == zones.Length - 1) return "The locker is open. Walk up to it and " + (touch ? "tap the button" : "press E") + " to take the missile.";
            if (!PowerOn)
                return generator != null && generator.PlayerNear
                    ? (touch ? "Hold the bar on screen until the generator starts." : "Hold E until the generator starts.")
                    : "Turn on the generator. It is here in the hangar (look for the GENERATOR label). Walk up to it and " + (touch ? "hold the button." : "hold E.");
            if (announceAfter != null) return "The door is open. Go through to the " + ZoneNames[level] + ".";
            if (Remaining > 0)
                return $"Clear the room: destroy all the robots ({Remaining} left). Robots with a blinking light on their chest drop a code number.";
            if (CanEnterCode)
                return Current.gate != null
                    ? "Room clear! Go to the code terminal by the exit door and type the code (top right) to unlock the door to the next area."
                    : "Room clear! Go to the locker keypad and type the code (top right) to open the missile locker.";
            return "Look for the robots you missed. You need every code number.";
        }

        void DrawObjective(float w, float y, float x, float width)
        {
            string text = ObjectiveText(out string title);
            if (string.IsNullOrEmpty(text)) return;
            var style = UIKit.Style(UIKit.Face.Body, 13, MenuStyle.Ink, TextAnchor.UpperLeft, true);
            float textH = style.CalcHeight(new GUIContent(text), width - 28f);
            var box = new Rect(x, y, width, textH + 40f);
            MenuStyle.Glass(box);
            MenuStyle.Text(new Rect(box.x + 14f, box.y + 9f, width - 28f, 14f), title, UIKit.Face.Heavy, 11, MenuStyle.Kicker, 0.12f, TextAnchor.MiddleLeft);
            UIKit.Text(new Rect(box.x + 14f, box.y + 28f, width - 28f, textH), text, style);
        }

        void Notify(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 3.5f;
        }

        void OnDestroy()
        {
            if (player != null) player.Respawned -= OnRespawned;
            foreach (var mesh in lockerMeshes) if (mesh != null) Destroy(mesh);
            foreach (var material in robotMaterials.Values) if (material != null) Destroy(material);
            if (Instance == this) Instance = null;
        }

        void OnGUI()
        {
            if (!ready || !Playing) return;
            UIKit.Begin();
            float w = UIKit.Width, h = UIKit.Height;
            if (CinematicActive)
            {
                DrawTransition(w, h);
                return;
            }

            if (phase == Phase.Fight)
            {
                foreach (var drop in ammoDrops) DrawWorldLabel(drop.pos + Vector3.up * 0.5f, "AMMO", 25f);
                if (CanEnterCode && Current.codePoint != null)
                    DrawWorldLabel(Current.codePoint.position + Vector3.up * 2f, Current.gate != null ? "CODE TERMINAL" : "KEYPAD", 100f);
                if (!PowerOn && generator != null)
                    DrawWorldLabel(generator.transform.position + Vector3.up * 2.9f, "GENERATOR", 120f);
            }
            else if (phase == Phase.Extract) DrawWorldLabel(extraction + Vector3.up, "ROCKET", 320f);

            float width = Mathf.Min(w - 104f, Mathf.Clamp(w * 0.26f, 236f, 294f));
            DrawDamageEdge(w, h);
            var top = new Rect(18f, 18f, width, 122f);
            MenuStyle.Glass(top);
            float tx = top.x + 16f, tw = width - 32f;
            MenuStyle.Text(new Rect(tx, top.y + 12f, tw, 14f), $"ROOM {RoomNumber} · {Remaining} LEFT", UIKit.Face.Heavy, 12, MenuStyle.Kicker, 0.08f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(tx, top.y + 27f, tw, 22f), ZoneNames[level].ToUpperInvariant(), UIKit.Face.Display, 17, MenuStyle.Ink, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(tx, top.y + 52f, tw, 16f), "HEALTH " + Mathf.CeilToInt(health), UIKit.Face.Heavy, 12,
                health < MaxHealth * 0.3f ? new Color(1f, 0.45f, 0.35f) : MenuStyle.Muted, 0.04f, TextAnchor.MiddleLeft);
            MenuStyle.Progress(new Rect(tx, top.y + 72f, tw, 5f), health / MaxHealth);
            if (shield != null) shield.DrawBar(new Rect(tx, top.y + 86f, tw, 26f));
            if (shield != null) shield.DrawOverlay(w, h);
            DrawHitMarks(w, h);

            bool compact = w < 620f;
            var code = new Rect(compact ? 18f : w - width - 92f, compact ? 148f : 18f, width, 80f);
            DrawCode(code);
            if (phase == Phase.Keypad) { DrawKeypad(w, h); return; }

            string label = phase switch
            {
                Phase.Extract => "RETURN TO THE ROCKET",
                Phase.Locker => level == 5 ? "TAKE THE MISSILE"
                    : NearCode(InteractionRange) || Near(Current.locker, InteractionRange) ? "COLLECT LOCKER CONTENTS" : "LASERS DOWN · MOVE ON",
                _ => !PowerOn ? (generator != null && generator.PlayerNear ? "HOLD E TO TURN ON THE GENERATOR" : "TURN ON THE GENERATOR")
                    : CanEnterCode ? (Current.gate != null ? "ENTER THE CODE AT THE DOOR TERMINAL" : "FIND THE LOCKER KEYPAD")
                    : level == 0 && ControlWords.Touch ? "HOLD FIRE TO SHOOT · TAP R TO RELOAD"
                    : level == 0 ? "LEFT CLICK / F TO FIRE · R TO RELOAD" : "DESTROY THE ROBOTS"
            };
            if (ControlWords.Touch && phase == Phase.Fight && !PowerOn && generator != null && generator.PlayerNear) label = "HOLD TO TURN ON THE GENERATOR";
            float promptWidth = Mathf.Min(w - 42f, 450f);
            var prompt = new Rect((w - promptWidth) * 0.5f, h - 72f, promptWidth, 49f);
            DrawGravityWarning(w, prompt.y - 46f);
            if (generator != null) generator.DrawPrompt(w, h);
            DrawTitleCard(w, h);
            if (showControls) { DrawControls(w, h); return; }
            DrawObjective(w, code.yMax + 10f, code.x, compact ? width : width + 74f);
            if (tutorial != null && !tutorial.Done && phase == Phase.Fight && (generator == null || !generator.PlayerNear))
            {
                tutorial.Draw(w, h);
                return;
            }
            if (phase == Phase.Locker && (NearCode(InteractionRange) || Near(Current.locker, InteractionRange)))
            {
                if (MenuStyle.Button(prompt, ControlWords.Touch ? label : "E · " + label, primary: true)) ClaimLocker();
            }
            else
            {
                MenuStyle.Glass(prompt);
                var message = Time.unscaledTime < noticeUntil ? notice : label;
                UIKit.Text(new Rect(prompt.x + 14f, prompt.y, prompt.width - 28f, prompt.height), message,
                    UIKit.Style(UIKit.Face.Heavy, 14, MenuStyle.Ink, TextAnchor.MiddleCenter, true));
            }
        }

        /// <summary>
        /// Damage direction: a red arc around the crosshair that points at whoever hit you (top = in front,
        /// bottom = behind) and tracks them as you turn, fading over a second or so.
        /// </summary>
        void DrawHitMarks(float w, float h)
        {
            if (hitMarks.Count == 0 || gun.view == null) return;
            if (hitArc == null) hitArc = MakeHitArc();
            var cam = gun.view.transform;
            var center = new Vector2(w * 0.5f, h * 0.5f);
            float radius = Mathf.Min(w, h) * 0.26f;
            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            for (int i = hitMarks.Count - 1; i >= 0; i--)
            {
                float age = Time.time - hitMarks[i].time;
                if (age > HitMarkLife) { hitMarks.RemoveAt(i); continue; }
                Vector3 local = cam.InverseTransformDirection(hitMarks[i].from - cam.position);
                float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg; // 0 = straight ahead, clockwise
                float a = Mathf.Clamp01(age / 0.06f) * (1f - Mathf.SmoothStep(0f, 1f, (age - 0.35f) / (HitMarkLife - 0.35f)));
                float pulse = 1f + 0.12f * Mathf.Clamp01(1f - age / 0.25f);
                GUI.matrix = oldMatrix;
                GUIUtility.RotateAroundPivot(angle, center * UIKit.Scale);
                var r = new Rect(center.x - radius * 0.55f * pulse, center.y - radius * pulse - 46f, radius * 1.1f * pulse, 64f * pulse);
                GUI.color = new Color(1f, 0.12f, 0.08f, a * 0.95f);
                GUI.DrawTexture(r, hitArc, ScaleMode.StretchToFill, true);
            }
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        /// <summary>A soft crescent: bright on its outer edge, fading inwards and towards both tips.</summary>
        static Texture2D MakeHitArc()
        {
            const int W = 128, H = 48;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f) * 2f - 1f;            // -1..1 across
                    float v = 1f - y / (H - 1f);                 // GUI textures are flipped: v = 0 at the top edge
                    float curve = 0.55f * u * u;                 // arc bows towards the screen centre at the tips
                    float d = v - curve;                         // distance below the arc's outer edge
                    float band = Mathf.Clamp01(1f - Mathf.Abs(d - 0.24f) / 0.26f);
                    float tips = Mathf.Clamp01((1f - Mathf.Abs(u)) / 0.35f);
                    float a = Mathf.Sqrt(band) * band * tips;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        void DrawGravityWarning(float w, float y)
        {
            foreach (var zone in GravityZone.All)
            {
                if (zone == null || !zone.autoCycle) continue;
                Vector3 local = zone.transform.InverseTransformPoint(player.transform.position);
                Vector3 half = zone.size * 0.5f + Vector3.one * 4f; // warn a few metres before the doorway too
                if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y || Mathf.Abs(local.z) > half.z) continue;
                bool failing = zone.Mode != GravityMode.Down;
                if (!failing && !zone.AutoWarningActive) continue;
                string text = failing
                    ? (zone.Mode == GravityMode.Up ? "GRAVITY FLIPPED" : "ZERO GRAVITY") + $" · {Mathf.CeilToInt(zone.AutoTimeLeft)}s"
                    : (zone.autoSequence[0] == GravityMode.Up ? "GRAVITY FLIP IN " : "GRAVITY FAILING IN ") + Mathf.CeilToInt(zone.AutoTimeLeft);
                var r = new Rect((w - 320f) * 0.5f, y, 320f, 38f);
                bool blink = failing || Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.3f;
                MenuStyle.Tile(r, 2, primary: blink, muted: !blink);
                MenuStyle.Text(r, text, UIKit.Face.Heavy, 14, MenuStyle.Ink, 0.08f);
                return;
            }
        }

        void DrawCode(Rect box)
        {
            MenuStyle.Glass(box);
            MenuStyle.Text(new Rect(box.x, box.y + 10f, box.width, 14f), Current.gate != null ? "DOOR CODE" : "LOCKER CODE", UIKit.Face.Heavy, 12, MenuStyle.Kicker, 0.12f);
            var digits = Current.digits;
            float gap = Mathf.Min((box.width - 24f) / CodeLengths[level], 40f);
            float x = box.center.x - gap * CodeLengths[level] * 0.5f;
            for (int i = 0; i < CodeLengths[level]; i++)
            {
                bool fresh = i == digits.Count - 1 && Time.unscaledTime < digitFlash;
                var rect = new Rect(x + i * gap, box.y + 30f, gap - 4f, 38f);
                MenuStyle.Tile(rect, i % 4, primary: fresh || i < digits.Count, muted: i >= digits.Count);
                MenuStyle.Text(rect, i < digits.Count ? digits[i].ToString() : "_", UIKit.Face.Display, 20, MenuStyle.Ink, yOffset: -2f);
            }
        }

        void DrawKeypad(float w, float h)
        {
            UIKit.Fill(new Rect(0, 0, w, h), new Color(0.02f, 0.05f, 0.09f, 0.78f));
            float width = Mathf.Min(w - 30f, 450f);
            var box = new Rect((w - width) * 0.5f, (h - 522f) * 0.5f, width, 522f);
            MenuStyle.Panel(box, pause: true);
            DrawCode(new Rect(box.x + 20f, box.y + 18f, width - 40f, 78f));
            bool wait = Time.unscaledTime < retryAt;
            MenuStyle.Text(new Rect(box.x, box.y + 102f, width, 50f), entry.PadRight(CodeLengths[level], '–'), UIKit.Face.Display, 35, 1f, 0.15f);
            float tileWidth = (width - 60f) / 3f;
            for (int i = 0; i < 12; i++)
            {
                string label = i < 9 ? (i + 1).ToString() : i == 9 ? "Clear" : i == 10 ? "0" : "Enter";
                var tile = new Rect(box.x + 20f + i % 3 * (tileWidth + 10f), box.y + 162f + i / 3 * 61f, tileWidth, 52f);
                if (!MenuStyle.Button(tile, label, cut: i % 4, primary: i == 11, enabled: !wait)) continue;
                if (i == 9) entry = "";
                else if (i == 11) { SubmitCode(); return; }
                else AppendDigit(i == 10 ? 0 : i + 1);
            }
            string status = wait ? "Incorrect code · retry in " + Mathf.CeilToInt(retryAt - Time.unscaledTime) + "s"
                : Time.unscaledTime < noticeUntil ? notice : "";
            var statusRect = new Rect(box.x, box.y + 409f, width, 28f);
            if (wait)
            {
                var red = new Color(1f, 0.32f, 0.25f);
                UIKit.Frame(box, red, 2f);
                UIKit.Text(statusRect, status, UIKit.Style(UIKit.Face.Heavy, 14, red, TextAnchor.MiddleCenter));
            }
            else MenuStyle.Text(statusRect, status, UIKit.Face.Heavy, 14, 1f);
            if (MenuStyle.Button(new Rect(box.center.x - 62f, box.yMax - 65f, 124f, 46f), "Back", cut: 3)) closeKeypad = true;
        }

        void DrawTransition(float w, float h)
        {
            if (phase == Phase.Story) { DrawStory(w, h); return; }
            if (phase == Phase.Docking && landingShip != null) { DrawLanding(w, h); return; }
            bool hasShot = phase == Phase.LockerReveal ? lockerCamera != null
                : rocketVisual != null && rocketVisual.gameObject.activeSelf;
            var scrim = new Rect(0f, 0f, w, h);
            if (!hasShot) UIKit.Fill(scrim, new Color(0.02f, 0.05f, 0.09f, 0.79f));
            else
            {
                UIKit.Fill(new Rect(0f, 0f, w, 35f), Color.black);
                UIKit.Fill(new Rect(0f, h - 187f, w, 187f), new Color(0.01f, 0.02f, 0.04f, 0.93f));
            }
            var center = new Rect(18f, hasShot ? h - 180f : h * 0.39f, w - 36f, 55f);
            string title = phase switch
            {
                Phase.Docking => "DOCKING WITH THE STATION",
                Phase.LockerReveal => "MISSILE UNLOCKED",
                Phase.Departure => "UNDOCKING",
                _ => "MISSILE SECURED"
            };
            MenuStyle.Text(center, title, UIKit.Face.Display, Mathf.RoundToInt(Mathf.Min(41f, w / 15f)), 1f);
            string subtitle = phase switch
            {
                Phase.Docking => "Mars is in danger. Find the station's missile and bring it back to the rocket.",
                Phase.LockerReveal => "Take the missile and return to the docking bay.",
                _ => "The rocket leaves the station. The next stop is Jupiter."
            };
            MenuStyle.Paragraph(new Rect(30f, center.yMax + 8f, w - 60f, 50f), subtitle, UIKit.Face.Body, 18, 0.92f);
            if (MenuStyle.Button(new Rect(w * 0.5f - 89f, center.yMax + (hasShot ? 60f : 83f), 178f, 52f),
                phase == Phase.Complete ? "Main Menu" : "Skip", primary: true))
            {
                if (phase == Phase.Complete) GameFlow.LoadMenu();
                else FinishTransition();
            }
        }

        void DrawLanding(float w, float h)
        {
            float u = TransitionProgress;
            float bar = Mathf.Round(h * 0.11f);
            UIKit.Fill(new Rect(0f, 0f, w, bar), Color.black);
            UIKit.Fill(new Rect(0f, h - bar, w, bar), Color.black);
            // fade in from the story's black, a dip to black on the cut, and out at the end
            float black = Mathf.Max(Mathf.Clamp01(1f - u / 0.06f), Mathf.Clamp01(1f - Mathf.Abs(u - CutAt) / 0.025f));
            if (black > 0f) UIKit.Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, black));
            string line = u < 0.22f ? "Station in sight. Starting the approach."
                : u < CutAt ? "Docking bay doors are open. Lining up."
                : u < 0.9f ? "Slowing down... hovering into the hangar."
                : "Touchdown. The station is quiet. Too quiet.";
            MenuStyle.Text(new Rect(0f, h - bar + (bar - 24f) * 0.5f, w, 24f), line, UIKit.Face.Body, 18, new Color(0.92f, 0.94f, 1f, 0.95f));
            var skip = new Rect(w - 190f, h - bar + (bar - 30f) * 0.5f, 160f, 30f);
            MenuStyle.Text(skip, ControlWords.Touch ? "Skip" : "Skip · Space", UIKit.Face.Heavy, 13, new Color(0.85f, 0.88f, 0.95f, 0.7f), 0.04f, TextAnchor.MiddleRight);
            if (Event.current.type == EventType.MouseDown && skip.Contains(Event.current.mousePosition)) { Event.current.Use(); FinishTransition(); }
        }

        void DrawWorldLabel(Vector3 point, string label, float range)
        {
            if (gun.view == null) return;
            var screen = gun.view.WorldToScreenPoint(point);
            if (screen.z <= 0f || screen.z > range) return;
            var rect = new Rect(screen.x / UIKit.Scale - 35f, (Screen.height - screen.y) / UIKit.Scale, 70f, 22f);
            MenuStyle.Text(rect, label, UIKit.Face.Heavy, 12, 1f);
        }
    }
}
