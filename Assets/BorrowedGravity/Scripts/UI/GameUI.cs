using System;
using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// In-game HUD, built only from the art kit's HUD design (<see cref="HudIcons"/> + <see cref="UIKit"/>):
    /// power rings for A (sun) and B (glow), objective banner, gravity indicator, danger banner with countdown ring,
    /// checkpoint banner, engine meter + tilt gauge, player tags / off-screen arrows, and the story / pause /
    /// stage-complete screens. Other scripts talk to it through the static methods.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        static GameUI instance;

        public HudIcons icons;
        public PlayerController playerA, playerB;
        public GravityPower gravityPower;
        public NullifyPower nullifyPower;
        public string controlsA = "WASD / arrows move · mouse or drag to look · Space jump · E switch zone gravity";
        public string controlsB = "WASD / arrows move · mouse or drag to look · Space jump · E tap: nullify, hold: steer";

        class Timed { public string text; public float until; public HudHazard hazard; public float countdownEnd; public float start; }
        Timed warning, checkpoint, message, hint;
        readonly Dictionary<PlayerController, Timed> toasts = new Dictionary<PlayerController, Timed>();
        string countdownLabel;
        Func<float> countdownValue;
        HudObjective objective = HudObjective.ReachStation;
        string objectiveText = "";
        string sectionTitle = "";
        string sideTitle, sideText;
        float sideSince;
        StageManager sideStage;
        float sectionUntil;
        bool showHelp = false;

        void Awake()
        {
            instance = this;
            useGUILayout = false; // no GUILayout here: skip IMGUI's extra layout pass every frame
        }

        // ---------- static API ----------

        /// <summary>Seconds left on the running countdown, or -1 (streamed to the joining phone).</summary>
        public static float CountdownLeft => instance != null && instance.countdownValue != null ? Mathf.Max(0f, instance.countdownValue()) : -1f;

        public static void ShowWarning(HudHazard hazard, string text, float countdown, float duration)
        {
            text = ControlWords.Instruction(text);
            NetSession.UiWarning(hazard, text, countdown, duration);
            if (instance == null) return;
            instance.warning = new Timed { text = text, hazard = hazard, start = Time.time, until = Time.time + Mathf.Max(duration, countdown), countdownEnd = countdown > 0f ? Time.time + countdown : 0f };
        }

        public static void ShowCheckpoint(string label)
        {
            NetSession.UiText(1, label);
            if (instance != null) instance.checkpoint = new Timed { text = label, start = Time.time, until = Time.time + 2.6f };
        }

        public static void ShowMessage(string text, float duration)
        {
            text = ControlWords.Instruction(text);
            NetSession.UiText(2, text, duration);
            if (instance != null) instance.message = new Timed { text = text, start = Time.time, until = Time.time + duration };
        }

        /// <summary>How long an instruction notification stays on screen (seconds).</summary>
        public const float HintSeconds = 3f;

        public static void ShowHint(string text, float duration)
        {
            duration = Mathf.Min(duration, HintSeconds);
            text = ControlWords.Instruction(text);
            NetSession.UiText(3, text, duration);
            if (instance != null) instance.hint = new Timed { text = text, start = Time.time, until = Time.time + duration };
        }

        public static void Toast(PlayerController p, string text)
        {
            if (p != null) NetSession.UiToast(p.playerIndex, text);
            if (instance != null && p != null) instance.toasts[p] = new Timed { text = text, until = Time.time + 1.8f };
        }

        public static void SetObjective(HudObjective o, string text)
        {
            NetSession.UiObjective(o, text);
            if (instance == null) return;
            instance.objective = o;
            instance.objectiveText = ControlWords.Instruction(text);
        }

        /// <summary>The hint for the hurdle the player is at: a small box on the right (under the pause button) that stays
        /// until the next hurdle replaces it or the level changes. Pop-ups that come and go use the top centre.</summary>
        public static void SetSideHint(string title, string text)
        {
            if (instance == null) return;
            instance.sideTitle = CleanTitle(title);
            instance.sideText = ControlWords.Instruction(text);
            instance.sideSince = Time.time;
            instance.sideStage = StageManager.Instance;
        }

        public static void ClearSideHint() { if (instance != null) instance.sideText = null; }

        static string CleanTitle(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = System.Text.RegularExpressions.Regex.Replace(t, @"^\s*\d+(\.\d+)?\s*", "");
            int dash = t.IndexOf('—');
            if (dash > 0) t = t.Substring(0, dash);
            return t.Trim();
        }

        public static void SetSection(string title)
        {
            NetSession.UiText(6, title);
            if (instance == null) return;
            instance.sectionTitle = title;
            instance.sectionUntil = Time.time + 5f;
        }

        public static void StartCountdown(string label, HudHazard hazard, Func<float> secondsLeft)
        {
            NetSession.UiCountdown(label, hazard, true);
            if (instance == null) return;
            instance.countdownLabel = label;
            instance.countdownValue = secondsLeft;
        }

        public static void StopCountdown()
        {
            NetSession.UiCountdown("", HudHazard.General, false);
            if (instance != null) instance.countdownValue = null;
        }

        void Update()
        {
            if (PlayerKeys.Pressed(UnityEngine.InputSystem.Key.H)) showHelp = !showHelp;
        }

        // ---------- drawing ----------

        static float Fade(Timed t, float inTime = 0.2f, float outTime = 0.35f)
        {
            if (t == null) return 0f;
            float a = Mathf.Clamp01((Time.time - t.start) / inTime);
            float b = Mathf.Clamp01((t.until - Time.time) / outTime);
            return Mathf.Min(a, b);
        }

        void OnGUI()
        {
            UIKit.Begin();
            float w = UIKit.Width, h = UIKit.Height;
            var sm = StageManager.Instance;
            if (WantsBackdrop(sm))
            {
                if (capturing) return; // nothing over the game while its still is taken
                if (frosted != null) GUI.DrawTexture(new Rect(0, 0, w, h), frosted, ScaleMode.StretchToFill);
                UIKit.Fill(new Rect(0, 0, w, h), sm.MissionShowing ? new Color(0.03f, 0.11f, 0.18f, frosted != null ? 0.3f : 0.5f)
                                                    : new Color(0.02f, 0.063f, 0.114f, frosted != null ? 0.74f : 0.8f));
                if (sm.MissionShowing) DrawMission(w, h, sm);
                else if (sm.State == StageState.Intro) DrawIntro(w, h, sm);
                else if (sm.State == StageState.Paused) DrawPause(w, h, sm);
                else DrawComplete(w, h, sm);
                return;
            }
            SettingsOpen = false;
            if (Chapter2.Ch2Station.Instance != null)
            {
                if (!Chapter2.Ch2Station.Instance.OwnsInput) DrawPauseButton(w, sm);
                return;
            }

            // split-screen divider (offline with two players; online / solo each screen shows one player)
            if (!NetSession.Online && !GameFlow.Solo)
            {
                MenuStyle.Line(w * 0.5f - 0.5f, 0, 1f, MenuStyle.W50, h);
            }
            DrawWorldMarkers();
            DrawPanels(w);
            DrawPauseButton(w, sm);
            // the centre banners stack top-down in this order, so two at once never overlap
            // (the pause button is on the right edge now, so the column starts near the top)
            bool stacked = StackedHud(w);
            slot = stacked ? 108f : 20f;
            DrawObjective(w, sm);
            int parts = NetSession.IsClient ? NetHud.partsMask : PartsMask();
            if ((parts & HuntFlag) != 0) DrawParts(w, parts & 15);
            if (ReactorHub.Instance != null && sm != null && sm.State == StageState.Playing) DrawReactorParts(w);
            DrawEngine(w, h);
            DrawMessages(w, h);
            DrawWarning(w);
            DrawAutoZoneWarning(w);
            DrawCheckpoint(w);
            DrawCountdown(w);
            if (!TutorialPrompts.Showing) DrawSideHint(w, sm);
            DrawHelp(w, h, sm);
        }

        void DrawSideHint(float w, StageManager sm)
        {
            if (sm == null || sm.State != StageState.Playing) return;
            if (string.IsNullOrEmpty(sideText) && sideStage == sm) return;
            if (sideStage != sm)
            {
                // a new level: the old hurdle's hint is gone, and the level's own first tip takes its place
                int n = Mathf.Clamp(sm.stageNumber, 1, StartTips.Length);
                sideTitle = "How to play"; sideText = ControlWords.Instruction(StartTips[n - 1]);
                sideStage = sm; sideSince = Time.time;
            }
            float a = Mathf.Clamp01((Time.time - sideSince) / 0.3f);
            float width = leftPanel.width > 0f ? leftPanel.width : (w < 1150f ? 260f : 300f);
            var pause = PauseButtonRect(w);
            bool below = w < width * 2f + 56f;
            var body = UIKit.Style(UIKit.Face.Body, width > 280f ? 14 : 12, MenuStyle.White(a), TextAnchor.UpperLeft, true);
            float textH = body.CalcHeight(new GUIContent(sideText), width - 28f);
            var r = new Rect(below ? 18f : w - 18f - width, below ? slot : pause.yMax + 10f, width, textH + 44f);
            MenuStyle.Glass(r, alpha: a);
            MenuStyle.Text(new Rect(r.x + 14f, r.y + 10f, r.width - 28f, 14f), string.IsNullOrEmpty(sideTitle) ? "HINT" : "HINT  ·  " + sideTitle.ToUpperInvariant(),
                UIKit.Face.Heavy, 10, MenuStyle.Kicker, 0.08f, TextAnchor.UpperLeft);
            UIKit.Text(new Rect(r.x + 14f, r.y + 30f, r.width - 28f, textH + 4f), sideText, body);
        }

        float slot;

        /// <summary>The next free spot (top y) in the centre column of banners; the next one goes below it.</summary>
        float Slot(float height)
        {
            float y = slot;
            slot += height + 10f;
            return y;
        }

        // ---------- frosted backdrop: a blurred still of the game behind the pause menu and the stage cards ----------

        RenderTexture frosted;
        bool capturing;

        static bool WantsBackdrop(StageManager sm) =>
            sm != null && sm.isActiveAndEnabled && (sm.MissionShowing || sm.State == StageState.Intro || sm.State == StageState.Paused || sm.State == StageState.Complete);

        void LateUpdate()
        {
            bool want = WantsBackdrop(StageManager.Instance);
            if (want && frosted == null && !capturing) StartCoroutine(CaptureBackdrop());
            else if (!want && frosted != null && !capturing) ReleaseBackdrop();
        }

        void OnDisable() { capturing = false; ReleaseBackdrop(); }

        void ReleaseBackdrop()
        {
            if (frosted == null) return;
            frosted.Release();
            Destroy(frosted);
            frosted = null;
        }

        System.Collections.IEnumerator CaptureBackdrop()
        {
            capturing = true;
            yield return new WaitForEndOfFrame();
            Texture2D shot = null;
            try { shot = ScreenCapture.CaptureScreenshotAsTexture(); }
            catch (System.Exception e) { Debug.LogWarning("[UI] backdrop capture failed: " + e.Message); }
            if (shot != null)
            {
                // Blit leaves its last low-resolution target active for other end-of-frame work.
                var previous = RenderTexture.active;
                try { if (WantsBackdrop(StageManager.Instance)) frosted = Blur(shot); }
                finally
                {
                    RenderTexture.active = previous;
                    Destroy(shot);
                }
            }
            capturing = false;
        }

        /// <summary>Halve the image a few times (each bilinear halving averages 2x2 pixels), then scale it back up
        /// step by step: a cheap, smooth blur that works on every phone.</summary>
        static RenderTexture Blur(Texture src)
        {
            int w = Mathf.Max(8, src.width / 2), h = Mathf.Max(8, src.height / 2);
            var cur = RenderTexture.GetTemporary(w, h, 0);
            Graphics.Blit(src, cur);
            for (int i = 0; i < 4; i++)
            {
                w = Mathf.Max(4, w / 2); h = Mathf.Max(4, h / 2);
                var next = RenderTexture.GetTemporary(w, h, 0);
                Graphics.Blit(cur, next);
                RenderTexture.ReleaseTemporary(cur);
                cur = next;
            }
            for (int i = 0; i < 2; i++)
            {
                var up = RenderTexture.GetTemporary(w * 2, h * 2, 0);
                Graphics.Blit(cur, up);
                RenderTexture.ReleaseTemporary(cur);
                cur = up;
                w *= 2; h *= 2;
            }
            var result = new RenderTexture(w * 2, h * 2, 0) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            Graphics.Blit(cur, result);
            RenderTexture.ReleaseTemporary(cur);
            return result;
        }

        Texture2D GravityIcon(GravityMode m)
        {
            if (icons == null) return null;
            switch (m)
            {
                case GravityMode.Up: return icons.Gravity_Up;
                case GravityMode.Zero: return icons.Gravity_Zero;
                case GravityMode.Left: return icons.Gravity_Left;
                case GravityMode.Right: return icons.Gravity_Right;
                case GravityMode.Forward:
                case GravityMode.Back: return icons.Gravity_Off;
                default: return icons.Gravity_Down;
            }
        }

        // ---------- HUD in the main-menu style: white hairlines and letter-spaced white text only ----------

        /// <summary>Plain words for a zone's gravity: ON or OFF first, and which way only when it isn't the usual down.</summary>
        static string ModeLabel(GravityMode m)
        {
            switch (m)
            {
                case GravityMode.Down: return "GRAVITY ON";
                case GravityMode.Zero: return "GRAVITY OFF";
                case GravityMode.Up: return "GRAVITY ON · UPSIDE DOWN";
                case GravityMode.RadialIn: return "GRAVITY ON · TO RING";
                case GravityMode.RadialOut: return "GRAVITY ON · OUTWARD";
                default: return "GRAVITY ON · SIDEWAYS";
            }
        }

        /// <summary>A player's power panel: outline + brackets, a dotted cooldown ring with the letter, name and status.</summary>
        void PowerPanel(Rect panel, string letter, string role, float fill, bool activeGlow, string line1, string line2, bool ringRight)
        {
            MenuStyle.Glass(panel);
            bool compact = panel.width < 266f;
            float badge = compact ? 47f : 64f;
            var ringC = new Vector2(ringRight ? panel.xMax - badge * 0.63f : panel.x + badge * 0.63f, panel.center.y);
            var badgeRect = new Rect(ringC.x - badge / 2f, ringC.y - badge / 2f, badge, badge);
            badgeRect = new Rect(ringC.x - badge * 0.3f, panel.y + 16f, badge * 0.6f, badge * 0.6f);
            if (activeGlow) MenuStyle.Tile(badgeRect, 1, primary: true); else MenuStyle.Badge(badgeRect);
            MenuStyle.Text(badgeRect, letter, UIKit.Face.Display, compact ? 16 : 20, MenuStyle.Ink, yOffset: -1f);
            float tx = ringRight ? panel.x + 13f : panel.x + badge + 16f;
            float tw = panel.width - badge - 30f;
            MenuStyle.Text(new Rect(tx, panel.y + 12f, tw, 13f), "PLAYER " + letter, UIKit.Face.Heavy, compact ? 10 : 12, MenuStyle.Kicker, 0.08f, TextAnchor.UpperLeft);
            MenuStyle.Text(new Rect(tx, panel.y + 27f, tw, 19f), role.ToUpperInvariant(), UIKit.Face.Display, compact ? 13 : 17, MenuStyle.Ink, 0f, TextAnchor.UpperLeft);
            MenuStyle.Text(new Rect(tx, panel.y + 49f, tw, 16f), line1, UIKit.Face.Heavy, compact ? 10 : 13, MenuStyle.Ink, 0f, TextAnchor.UpperLeft);
            MenuStyle.Text(new Rect(tx, panel.y + 66f, tw, 15f), line2, UIKit.Face.Body, compact ? 10 : 13, MenuStyle.Muted, 0f, TextAnchor.UpperLeft);
            MenuStyle.Progress(new Rect(tx, panel.y + 82f, tw, 4f), fill);
        }

        /// <summary>What a player's power panel shows (computed on the host / offline, streamed to joining devices).</summary>
        public struct PanelInfo
        {
            public string role, line1, line2;
            public float fill;
            public bool active;
        }

        public static PanelInfo PanelFor(PlayerController p)
        {
            var info = new PanelInfo { role = "", line1 = "", line2 = "", fill = 1f };
            if (p == null) return info;
            var gp = p.GetComponent<GravityPower>();
            var np = p.GetComponent<NullifyPower>();
            bool g = gp != null && gp.enabled, n = np != null && np.enabled;
            string nullLine = "";
            if (n)
            {
                var act = np.Active;
                nullLine = act != null ? "HOLDING  " + act.displayName.ToUpperInvariant()
                         : np.CooldownRemaining > 0f ? "RECHARGING"
                         : np.Target != null ? "TARGET  " + np.Target.displayName.ToUpperInvariant() : "NO TARGET IN FRONT";
                info.active = act != null;
            }
            if (g && n)
            {
                var zone = gp.Target;
                info.role = "GRAVITY + FREEZE";
                info.fill = 1f - gp.CooldownFraction;
                info.line1 = zone != null ? "E  " + ModeLabel(zone.Mode) : "E  NO ZONE NEARBY";
                info.line2 = "Q  " + nullLine.ToLowerInvariant();
            }
            else if (g)
            {
                var zone = gp.Target;
                info.role = "GRAVITY CONTROLLER";
                info.fill = 1f - gp.CooldownFraction;
                info.line1 = zone != null ? ModeLabel(zone.Mode) : "NO ZONE NEARBY";
                info.line2 = zone != null ? "E · switch gravity on / off" : "";
            }
            else if (n)
            {
                var act = np.Active;
                info.role = "GRAVITY NULLIFIER";
                info.fill = act != null ? act.RemainingFraction : 1f - np.CooldownFraction;
                info.line1 = nullLine;
                info.line2 = act != null ? "Hold POWER: steer · tap: drop" : np.CooldownRemaining > 0f ? "" : "E · nullify";
            }
            return info;
        }

        /// <summary>The players whose panels this device shows: its own online, A (solo) or A + B offline.</summary>
        static System.Collections.Generic.IEnumerable<int> LocalPlayers()
        {
            if (NetSession.Online) { yield return NetSession.LocalPlayer; yield break; }
            yield return 0;
            if (!GameFlow.Solo) yield return 1;
        }

        static bool StackedHud(float width) => width < 980f;

        void DrawSoloPowers(float w)
        {
            var player = Players.Get(0);
            if (player == null) return;
            float width = Mathf.Min(w - 100f, w < 1150f ? 268f : 292f);
            var card = new Rect(18f, 18f, width, 88f);
            leftPanel = card;
            MenuStyle.Glass(card);
            var gravity = player.GetComponent<GravityPower>();
            if (gravity != null && gravity.enabled)
            {
                var zone = gravity.Target;
                DrawPowerStatus(card, 10f, MenuStyle.Amber, ControlWords.Touch ? "GRAVITY" : "E · GRAVITY",
                    zone != null ? ModeLabel(zone.Mode) : "NO ZONE", 1f - gravity.CooldownFraction);
            }

            var freeze = player.GetComponent<NullifyPower>();
            if (freeze != null && freeze.enabled)
            {
                var active = freeze.Active;
                string status = active != null ? (freeze.Steering ? "STEERING" : "FROZEN") + $"  {active.Remaining:0.0}s"
                    : freeze.CooldownRemaining > 0f ? $"RECHARGING  {freeze.CooldownRemaining:0.0}s"
                    : freeze.Target != null ? "TARGET IN RANGE" : "NO TARGET";
                DrawPowerStatus(card, 47f, MenuStyle.Focus, ControlWords.Touch ? "FREEZE" : "Q · FREEZE",
                    status, active != null ? active.RemainingFraction : 1f - freeze.CooldownFraction);
            }
        }

        static void DrawPowerStatus(Rect card, float top, Color accent, string label, string status, float fraction)
        {
            var row = new Rect(card.x + 16f, card.y + top, card.width - 32f, 18f);
            MenuStyle.Text(row, label, UIKit.Face.Heavy, 14, accent, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Text(row, status, UIKit.Face.Heavy, 11, MenuStyle.Muted, 0.03f, TextAnchor.MiddleRight);
            MenuStyle.Progress(new Rect(row.x, row.yMax + 4f, row.width, 5f), fraction, accent);
        }

        /// <summary>The player panel at the top left this frame (the mission card sits under it); zero when none.</summary>
        Rect leftPanel;

        void DrawPanels(float w)
        {
            leftPanel = Rect.zero;
            if (GameFlow.Solo && !NetSession.Online)
            {
                DrawSoloPowers(w);
                return;
            }
            bool split = !NetSession.Online && !GameFlow.Solo;
            float available = split ? (w - 54f) * 0.5f : w - 112f;
            float width = Mathf.Clamp(available, 130f, w < 1150f ? 270f : 318f);
            int n = 0;
            foreach (int i in LocalPlayers())
            {
                var info = NetSession.IsClient ? NetHud.Panel(i) : PanelFor(Players.Get(i));
                if (string.IsNullOrEmpty(info.role)) continue;
                bool right = n == 1;
                var rect = new Rect(right ? w - 18f - width : 18f, 14f, width, 92f);
                if (!right) leftPanel = rect;
                PowerPanel(rect, GameFlow.Letter(i), info.role, info.fill, info.active,
                    ControlWords.PanelLine(info.line1), ControlWords.PanelLine(info.line2), right);
                n++;
            }
        }

        Rect Banner(float w, float maxWidth, float height, float extraSpace = 0f)
        {
            float width = Mathf.Min(maxWidth, w - (StackedHud(w) ? 168f : 36f));
            return new Rect((w - width) * 0.5f, Slot(height + extraSpace), width, height);
        }

        void DrawObjective(float w, StageManager sm)
        {
            if (sm == null || sm.State != StageState.Playing) return;
            string text = !string.IsNullOrEmpty(objectiveText) ? objectiveText : ControlWords.Instruction(sm.objectiveText);
            if (string.IsNullOrEmpty(text)) return;
            bool sectionOn = Time.time < sectionUntil && !string.IsNullOrEmpty(sectionTitle);
            float maxWidth = w < 1150f ? 360f : 460f;
            float width = leftPanel.width > 0f ? leftPanel.width : Mathf.Min(maxWidth, w - 36f);
            var objective = text.ToUpperInvariant();
            var font = UIKit.Style(UIKit.Face.Display, 16, MenuStyle.Ink, TextAnchor.MiddleLeft, true);
            float textHeight = Mathf.Max(22f, font.CalcHeight(new GUIContent(objective), width - 32f));
            float height = textHeight + 42f;
            var r = leftPanel.width > 0f ? new Rect(leftPanel.x, leftPanel.yMax + 9f, width, height)
                                         : Banner(w, width, height, sectionOn ? 24f : 0f);
            MenuStyle.Glass(r);
            string time = TimeOfDay.CurrentLabel;
            float timeW = string.IsNullOrEmpty(time) ? 0f : 60f;
            MenuStyle.Text(new Rect(r.x + 16f, r.y + 10f, width - 32f - timeW, 15f),
                StageShortTitle(sm.stageTitle).ToUpperInvariant(), UIKit.Face.Heavy, 12, MenuStyle.Kicker, 0.04f, TextAnchor.MiddleLeft);
            if (timeW > 0f)
                MenuStyle.Text(new Rect(r.xMax - timeW - 16f, r.y + 10f, timeW, 15f), time.ToUpperInvariant(),
                    UIKit.Face.Heavy, 10, MenuStyle.Muted, align: TextAnchor.MiddleRight);
            UIKit.Text(new Rect(r.x + 16f, r.y + 29f, width - 32f, textHeight), objective, font);
            if (StackedHud(w)) slot = Mathf.Max(slot, r.yMax + (sectionOn ? 34f : 10f));
            if (sectionOn)
            {
                float a = Mathf.Clamp01(sectionUntil - Time.time);
                MenuStyle.Text(new Rect(r.x, r.yMax + 6f, r.width, 18f), sectionTitle.ToUpperInvariant(), UIKit.Face.Heavy, 12, MenuStyle.W80 * a);
            }
        }

        static string StageShortTitle(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            int i = t.IndexOf('—');
            return i > 0 ? t.Substring(0, i).Trim() + "  ·  " + t.Substring(i + 1).Trim() : t;
        }

        void DrawAutoZoneWarning(float w)
        {
            foreach (var p in Players.All)
            {
                if (p == null) continue;
                var z = GravityZone.FindZone(p.transform.position, true);
                if (z == null || !z.autoCycle || !z.AutoWarningActive) continue;
                var r = Banner(w, 380f, 56f);
                MenuStyle.Glass(r);
                float pulse = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 5f));
                MenuStyle.Box(r, pulse, 1f, 8f);
                MenuStyle.Text(new Rect(r.x, r.y + 8, r.width, 20), $"GRAVITY SHIFT IN {Mathf.CeilToInt(z.AutoTimeLeft)}", UIKit.Face.Display, 16, 1f, 0.15f, TextAnchor.UpperCenter);
                MenuStyle.Text(new Rect(r.x, r.y + 32, r.width, 14), "Get over a safe grip!", UIKit.Face.Body, 12, MenuStyle.W80, 0f, TextAnchor.UpperCenter);
                return;
            }
        }

        void DrawCountdown(float w)
        {
            if (countdownValue == null) return;
            float left = Mathf.Max(0f, countdownValue());
            var c = new Vector2(w * 0.5f, Slot(128) + 52f);
            bool urgent = left < 10f;
            float a = urgent ? 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 6f)) : 1f;
            MenuStyle.Box(new Rect(c.x - 52, c.y - 52, 104, 104), MenuStyle.W50 * a, 1f, 52f);
            MenuStyle.Arc(c, 60f, (left % 60f) / 60f, a);
            MenuStyle.Text(new Rect(c.x - 52, c.y - 52, 104, 104), Mathf.CeilToInt(left).ToString(), UIKit.Face.Display, 34, a);
            MenuStyle.Text(new Rect(c.x - 220, c.y + 70, 440, 16), (countdownLabel ?? "").ToUpperInvariant(), UIKit.Face.Heavy, 12, MenuStyle.W80, 0.3f, TextAnchor.UpperCenter);
        }

        void DrawWarning(float w)
        {
            float a = Fade(warning);
            if (a <= 0f) return;
            var r = Banner(w, 600f, 84f);
            MenuStyle.Glass(r, alpha: a * 0.7f);
            float pulse = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 5f));
            MenuStyle.Box(r, pulse * a, 1f, 8f);
            MenuStyle.Text(new Rect(r.x + 18, r.y + 12, 200, 12), "WARNING", UIKit.Face.Heavy, 10, MenuStyle.W50 * a, 0.3f, TextAnchor.UpperLeft);
            bool counting = warning.countdownEnd > Time.time;
            float right = counting ? 90f : 18f;
            UIKit.Text(new Rect(r.x + 18, r.y + 28, r.width - 18 - right, r.height - 34), warning.text, UIKit.Style(UIKit.Face.Heavy, 16, MenuStyle.White(a), TextAnchor.UpperLeft, true));
            if (counting)
            {
                var c = new Vector2(r.xMax - 46, r.center.y);
                MenuStyle.Box(new Rect(c.x - 28, c.y - 28, 56, 56), MenuStyle.W50 * a, 1f, 28f);
                MenuStyle.Text(new Rect(c.x - 28, c.y - 28, 56, 56), Mathf.CeilToInt(warning.countdownEnd - Time.time).ToString(), UIKit.Face.Display, 22, a);
            }
        }

        void DrawCheckpoint(float w)
        {
            float a = Fade(checkpoint);
            if (a <= 0f) return;
            var r = Banner(w, 440f, 66f);
            MenuStyle.Glass(r, alpha: a * 0.7f);
            MenuStyle.Box(r, MenuStyle.W50 * a, 1f, 8f);
            MenuStyle.Text(new Rect(r.x, r.y + 12, r.width, 12), "CHECKPOINT", UIKit.Face.Heavy, 10, MenuStyle.W50 * a, 0.3f, TextAnchor.UpperCenter);
            MenuStyle.Text(new Rect(r.x, r.y + 30, r.width, 22), checkpoint.text.ToUpperInvariant(), UIKit.Face.Display, 18, a, 0.1f, TextAnchor.UpperCenter);
        }

        void DrawEngine(float w, float h)
        {
            var e = EngineCarrier.Instance;
            if (e == null) return;
            bool remote = NetSession.IsClient;
            float stab = remote ? NetHud.engineStability01 : e.Stability01;
            var r = Banner(w, 340f, 46f);
            MenuStyle.Glass(r);
            MenuStyle.Progress(new Rect(r.x + 16f, r.yMax - 14f, r.width - 32f, 5f), stab);
            MenuStyle.Text(new Rect(r.x, r.y + 2f, r.width, 29f), "ENGINE STABILITY  " + Mathf.RoundToInt(stab * 100) + "%", UIKit.Face.Heavy, 11, 1f, 0.25f);
        }

        void DrawParts(float w, int count)
        {
            var r = Banner(w, 320f, 40f);
            MenuStyle.Glass(r);
            MenuStyle.Text(new Rect(r.x + 19f, r.y, 100f, r.height), "ENGINE  " + count + " / 10",
                UIKit.Face.Heavy, 11, 1f, 0.065f, TextAnchor.MiddleLeft);
            float step = (r.width - 125f) / 10f;
            for (int i = 0; i < 10; i++)
            {
                var pip = new Rect(r.x + 110f + i * step, r.center.y - 4f, step * 0.69f, 8f);
                if (i < count) UIKit.Fill(pip, MenuStyle.Teal);
                else MenuStyle.Box(pip, MenuStyle.W50, 1f, 2f);
            }
        }

        /// <summary>Level 7 tracker, always on screen: how many reactor parts you have and how many are in the hub.</summary>
        void DrawReactorParts(float w)
        {
            var hub = ReactorHub.Instance;
            int fitted = hub.Count, held = ReactorPart.CarriedParts.Count, found = fitted + held;
            var r = Banner(w, 380f, 40f);
            MenuStyle.Glass(r);
            string label = found < 3 ? "REACTOR PARTS  " + found + " / 3" : fitted < 3 ? "ALL 3 FOUND · GO TO THE HUB" : "ENGINE ONLINE";
            MenuStyle.Text(new Rect(r.x + 19f, r.y, r.width - 150f, r.height), label, UIKit.Face.Heavy, 11, 1f, 0.065f, TextAnchor.MiddleLeft);
            for (int i = 0; i < 3; i++)
            {
                var pip = new Rect(r.xMax - 130f + i * 38f, r.center.y - 5f, 28f, 10f);
                if (i < fitted) UIKit.Fill(pip, MenuStyle.Teal);
                else if (i < found) UIKit.Fill(pip, new Color(1f, 0.84f, 0.62f));
                else MenuStyle.Box(pip, MenuStyle.W50, 1f, 2f);
            }
        }

        const int HuntFlag = 128;

        /// <summary>Two bits per half (A low, B high): 0 none, 1 waiting, 2 held, 3 installed. In a parts hunt: the flag + the count.</summary>
        public static int PartsMask()
        {
            var hunt = EnginePartHunt.Instance;
            if (hunt != null) return HuntFlag | hunt.Collected;
            int mask = 0;
            foreach (var part in EnginePart.All)
            {
                int s = part.State == EnginePart.PartState.Installed ? 3 : part.State == EnginePart.PartState.Held ? 2 : 1;
                mask |= s << (Mathf.Clamp(part.owner, 0, 1) * 2);
            }
            return mask;
        }

        void DrawMessages(float w, float h)
        {
            float a = Fade(message);
            if (a > 0f)
            {
                var status = Banner(w, 610f, 49f);   // short pop-ups sit at the top centre
                MenuStyle.Glass(status, alpha: a);
                UIKit.Text(status, message.text, UIKit.Style(UIKit.Face.Heavy, 17, MenuStyle.White(a), TextAnchor.MiddleCenter, true));
            }

            // instruction notification: slides in from the top, stays ~3 s, fades out
            float b = Fade(hint, 0.25f, 0.4f);
            if (b > 0f)
            {
                var r = Banner(w, 640f, 60f);
                MenuStyle.Glass(r, alpha: b);
                UIKit.Text(new Rect(r.x + 18f, r.y + 6f, r.width - 36f, r.height - 12f), hint.text, UIKit.Style(UIKit.Face.Body, 15, MenuStyle.White(b), TextAnchor.MiddleCenter, true));
            }
        }

        public static Rect PauseButtonRect(float w)
        {
            const float size = 56f;
            return new Rect(w - 18f - size, !NetSession.Online && !GameFlow.Solo ? 114f : 18f, size, size);
        }

        void DrawPauseButton(float w, StageManager sm)
        {
            if (sm == null || sm.State != StageState.Playing) return;
            var r = PauseButtonRect(w);
            MenuStyle.Glass(r, 16f);
            if (r.Contains(Event.current.mousePosition)) MenuStyle.Box(r, 0.7f, 1.5f, 16f);
            UIKit.Fill(new Rect(r.center.x - 8f, r.y + 17f, 5f, 19f), MenuStyle.Ink);
            UIKit.Fill(new Rect(r.center.x + 3f, r.y + 17f, 5f, 19f), MenuStyle.Ink);
            if (MenuStyle.Click(r)) sm.TogglePause();
        }

        void DrawHelp(float w, float h, StageManager sm)
        {
            if (sm != null && sm.ResetHold > 0f)
            {
                var rr = new Rect(w * 0.5f - 140, h * 0.5f + 40, 280, 30);
                MenuStyle.Box(rr, MenuStyle.W50, 1f);
                UIKit.Fill(new Rect(rr.x + 4, rr.y + 4, (rr.width - 8) * sm.ResetHold / sm.holdToResetSeconds, rr.height - 8), MenuStyle.White(0.35f));
                MenuStyle.Text(rr, "RESET TO CHECKPOINT", UIKit.Face.Heavy, 11, 1f, 0.25f);
            }
            if (ControlWords.Touch) return; // the on-screen controls speak for themselves; no H key on a phone
            if (!showHelp)
            {
                MenuStyle.Text(new Rect(16, h - 28, 400, 18), "H · show controls", UIKit.Face.Body, 12, MenuStyle.W50, 0f, TextAnchor.MiddleLeft);
                return;
            }
            var r = new Rect(14, h - 86, w - 28, 72);
            MenuStyle.Glass(r);
            string first = GameFlow.Solo ? "WASD / arrows · move       Space · jump       E · change gravity" : controlsA;
            string second = GameFlow.Solo ? "Q · freeze / release       Hold Q + move · steer" : controlsB;
            MenuStyle.Text(new Rect(r.x + 16, r.y + 8, r.width - 32, 18), first, UIKit.Face.Body, 13, MenuStyle.W80, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(r.x + 16, r.y + 28, r.width - 32, 18), second, UIKit.Face.Body, 13, MenuStyle.W80, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(r.x + 16, r.y + 48, r.width - 32, 16), "Hold R · reset to checkpoint      Esc · pause      H · hide controls", UIKit.Face.Body, 11, MenuStyle.W50, 0f, TextAnchor.MiddleLeft);
        }

        static Camera CamFor(PlayerController p) => p != null && p.ViewCamera != null ? p.ViewCamera : Camera.main;

        /// <summary>A marker that would sit on the instruction board is moved just below it.</summary>
        static Rect ClearOfBoard(Rect r, Camera cam)
        {
            if (!InfoBoard.ShownRect(cam, out var board) || !board.Overlaps(r)) return r;
            r.y = board.yMax + 6f;
            return r;
        }

        void DrawWorldMarkers()
        {
            float s = UIKit.Scale, w = UIKit.Width, h = UIKit.Height;
            var me = Players.Get(NetSession.Online ? NetSession.LocalPlayer : 0);
            foreach (var p in Players.All)
            {
                if (p == null) continue;
                // online every marker is drawn in this device's own view; offline in the matching split half
                var cam = NetSession.Online ? CamFor(me) : CamFor(p);
                if (cam == null || !cam.isActiveAndEnabled) continue;
                Vector3 sp = cam.WorldToScreenPoint(p.transform.position + p.Up * 1.7f);
                var gp = new Vector2(sp.x / s, (Screen.height - sp.y) / s);
                bool onScreen = sp.z > 0 && gp.x > 0 && gp.x < w && gp.y > 0 && gp.y < h;
                if (onScreen)
                {
                    if (!GameFlow.Solo)
                    {
                        var tag = ClearOfBoard(new Rect(gp.x - 13, gp.y - 34, 26, 22), cam);
                        MenuStyle.Box(tag, MenuStyle.W80, 1f, 11f);
                        MenuStyle.Text(tag, p.displayName, UIKit.Face.Display, 12, 1f);
                    }
                    if (toasts.TryGetValue(p, out var t) && Time.time < t.until)
                    {
                        float tw = MenuStyle.Measure(t.text, UIKit.Face.Heavy, 13, 0f) + 30f;
                        var tr = new Rect(gp.x - tw * 0.5f, gp.y - 72, tw, 28);
                        MenuStyle.Box(tr, MenuStyle.W50, 1f);
                        MenuStyle.Text(tr, t.text, UIKit.Face.Heavy, 13, 1f);
                    }
                }
                else if (!GameFlow.Solo)
                {
                    var cpos = new Vector2(Mathf.Clamp(gp.x, 44, w - 44), Mathf.Clamp(gp.y, 150, h - 130));
                    if (sp.z < 0) cpos.y = h - 130;
                    var tag = new Rect(cpos.x - 15, cpos.y - 12, 30, 24);
                    MenuStyle.Box(tag, MenuStyle.W50, 1f, 12f);
                    MenuStyle.Text(tag, p.displayName, UIKit.Face.Display, 12, MenuStyle.W80);
                }
            }
            if (NetSession.IsClient) return; // the powers run on the host
            foreach (int i in LocalPlayers())
            {
                var pc = Players.Get(i);
                if (pc == null) continue;
                var cam = CamFor(pc);
                if (cam == null) continue;
                var np = pc.GetComponent<NullifyPower>();
                if (np != null && np.enabled && np.Active != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(np.Active.WorldBounds.center);
                    if (sp.z > 0)
                    {
                        var c = new Vector2(sp.x / s, (Screen.height - sp.y) / s);
                        MenuStyle.Arc(c, 30f, np.Active.RemainingFraction, 1f, 36, 3f);
                        MenuStyle.Text(new Rect(c.x - 30, c.y - 12, 60, 24), np.Active.Remaining.ToString("0.0"), UIKit.Face.Display, 14, 1f);
                    }
                }
                var gpw = pc.GetComponent<GravityPower>();
                if (gpw != null && gpw.enabled && gpw.Target != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(gpw.Target.transform.position);
                    if (sp.z > 0)
                    {
                        var c = new Vector2(sp.x / s, (Screen.height - sp.y) / s);
                        string label = ModeLabel(gpw.Target.Mode);
                        float tw = MenuStyle.Measure(label, UIKit.Face.Heavy, 11, 0.2f) + 24f;
                        var r = ClearOfBoard(new Rect(c.x - tw * 0.5f, c.y - 13, tw, 26), cam);
                        MenuStyle.Box(r, MenuStyle.W80, 1f, 13f);
                        MenuStyle.Text(r, label, UIKit.Face.Heavy, 11, 1f, 0.2f);
                    }
                }
            }
        }

        // the first tip of each level, in the hint box until the first hurdle replaces it
        static readonly string[] StartTips =
        {
            "Move and jump to the right. Press E to change gravity. Look at a loose thing and press Q to freeze it.",
            "Reach the vault at the end. Press E to change gravity, Q to freeze things. Hold Q and move to push them.",
            "Carry the core back to the ship. The station is falling apart, so keep moving!",
            "The ship is at the far end. Carry the core and keep moving. Press E to change gravity, Q to freeze things. Hints show up here as you go.",
            "Reach the repair bay at the end. Watch your timing on every jump.",
            "Cross the cranes. Look at a swinging seat and press Q to freeze it. Press E to flip gravity.",
            "Find the 3 glowing reactor parts (look for the light beams). Walk into one to pick it up. The first one is in this arena.\nThe Warden guards it. To beat it: look at it, press Q to freeze it, then quickly press E to hit it.",
        };

        static readonly string[] StageHints =
        {
            "Our engine is dead. Reach the station.",
            "Find the engine core.",
            "Get the core back to the ship — fast.",
            "Reach the ship before the light goes out.",
            "Fix the engine's wiring in the repair bay.",   // Stage 5
            "Cross the graveyard to the reactor parts.",
            "Beat the Warden. Fit the reactor parts."
        };

        void DrawIntro(float w, float h, StageManager sm)
        {
            float width = Mathf.Min(w - 36f, 740f);
            var card = new Rect((w - width) * 0.5f, h * 0.20f, width, 365f);
            MenuStyle.Panel(card);
            int stage = Mathf.Clamp(sm.stageNumber, 1, StageHints.Length);
            MenuStyle.Text(new Rect(card.x, card.y + 29f, width, 20f), "STAGE " + stage, UIKit.Face.Heavy, 13, MenuStyle.Kicker, 0.12f);
            string title = sm.stageTitle;
            int separator = title.IndexOf('—');
            if (separator >= 0) title = title.Substring(separator + 1).Trim();
            MenuStyle.DialogTitle(new Rect(card.x + 15f, card.y + 54f, width - 30f, 53f), title.ToUpperInvariant(), Mathf.RoundToInt(Mathf.Min(42f, width / 14f)));
            MenuStyle.Paragraph(new Rect(card.x + 24f, card.y + 116f, width - 48f, 36f),
                ControlWords.Instruction(sm.objectiveText), UIKit.Face.Heavy, 18, 0.95f);
            MenuStyle.Paragraph(new Rect(card.x + 24f, card.y + 153f, width - 48f, 38f),
                StageHints[stage - 1], UIKit.Face.Body, 14, 0.9f);
            MenuStyle.Paragraph(new Rect(card.x + 26f, card.y + 188f, width - 52f, 99f),
                IntroText(sm), UIKit.Face.Body, 16, 0.92f);
            var next = new Rect(card.center.x - 112f, card.yMax - 76f, 224f, 50f);
            MenuStyle.Tile(next, primary: true);
            MenuStyle.Text(next, "STARTING IN " + Mathf.CeilToInt(sm.IntroLeft), UIKit.Face.Display, 17, 1f, yOffset: -3f);
            MenuStyle.Text(new Rect(card.x, card.yMax + 15f, width, 22f),
                ControlWords.Touch ? "Tap to start now" : "Click or press Space to start now", UIKit.Face.Body, 14, 0.92f);
        }

        static string IntroText(StageManager sm)
        {
            if (!GameFlow.Solo || sm.stageNumber <= 7) return ControlWords.Instruction(sm.introText);
            string text;
            switch (sm.stageNumber)
            {
                case 1:
                    text = "Your ship's engine failed near a ruined orbital station. Cross the wreckage to reach the replacement engine. Use E to change gravity in marked zones, and Q to freeze an object. Hold Q and move to steer it.";
                    break;
                case 2:
                    text = "The station's gravity generators have gone haywire. Rooms flip, cargo drifts, and walls become floors. Change gravity and steer loose objects to reach the engine vault.";
                    break;
                case 3:
                    text = "The station is tearing itself apart. Carry the replacement engine across collapsing bridges, falling cables, and the gravity ring. Install it in the ship to escape.";
                    break;
                case 4:
                    text = "The engine is online, but a dead star is bending the debris field. Cross its shadow and reach the ship before the light goes out.";
                    break;
                case 5:
                    text = "The engine is installed, but the ship still needs repairs. Change gravity and freeze machinery to clear a path. Stay in the repair ring and dodge the strikes until the ship is ready.";
                    break;
                case 6:
                    text = "You landed in a graveyard of dead ships. Cross the old salvage cranes. Freeze a swinging seat to hold it still, and change gravity where the ground runs out.";
                    break;
                case 7:
                    text = "Find the ten missing engine parts. Freeze the Warden, then change the arena's gravity while it is frozen. Three hits will open a route back to the ship.";
                    break;
                default:
                    text = sm.introText;
                    break;
            }
            return ControlWords.Instruction(text);
        }

        // the mission banner when a stage starts: what to do, in one line
        static readonly (string title, string line)[] Missions =
        {
            ("REACH THE STATION", "Our engine is dead. The station ahead has what we need to fix it. Cross the wreckage to its airlock."),
            ("FIND THE ENGINE CORE", "We need the station's engine core to fix our engine. It's locked in the vault at the far end."),
            ("GET THE CORE TO THE SHIP", "The station is collapsing. Carry the core back before it's gone."),
            ("REACH THE SHIP", "The ship drifted into a dead star's shadow. Cross it before the light goes out."),
            ("FIX THE WIRING", "We need new wiring to fix our engine. Reach the repair bay and stay in the circle until it's done."),   // Stage 5
            ("CROSS THE SHIP GRAVEYARD", "We need reactor parts to fix our engine. They're past this graveyard of dead ships."),
            ("ENGINE ONLINE", "Pick up 3 reactor parts, put them in the hub by the ship, then run to the launch pad. Beat the Warden with Q, then E."),
        };

        void DrawMission(float w, float h, StageManager sm)
        {
            int n = Mathf.Clamp(sm.stageNumber, 1, Missions.Length);
            float left = sm.MissionSecondsLeft;
            // fade in over the first 0.3 s and out over the last 0.4 s
            float a = Mathf.Clamp01((StageManager.MissionSeconds - left) / 0.3f) * Mathf.Clamp01(left / 0.4f);
            float cy = h * 0.5f;
            MenuStyle.ShadowAlpha = 0f;
            var kick = MenuStyle.Kicker; kick.a = a;
            MenuStyle.Text(new Rect(0, cy - 85f, w, 16f), "MISSION  ·  STAGE " + n, UIKit.Face.Heavy, 13, kick, 0.12f);
            int size = Mathf.RoundToInt(Mathf.Min(72f, w / 15f));
            MenuStyle.Text(new Rect(0, cy - 62f + 4f, w, size + 8f), Missions[n - 1].title, UIKit.Face.Display, size, new Color(0.03f, 0.09f, 0.15f, a), -0.04f);
            MenuStyle.Text(new Rect(0, cy - 62f, w, size + 8f), Missions[n - 1].title, UIKit.Face.Display, size, new Color(0.96f, 0.97f, 0.96f, a), -0.04f);
            var muted = new Color(0.92f, 0.95f, 0.96f, a);
            MenuStyle.Text(new Rect(20f, cy + 20f, w - 40f, 24f), Missions[n - 1].line, UIKit.Face.Body, 18, muted);
            // a thin bar that runs out with the banner
            MenuStyle.Progress(new Rect(w * 0.5f - 138f, cy + 62f, 276f, 4f), Mathf.Clamp01(left / StageManager.MissionSeconds));
            MenuStyle.ShadowAlpha = 0.35f;
        }

        /// <summary>The settings screen is open over the pause menu (on this device only).</summary>
        public static bool SettingsOpen;

        void DrawPause(float w, float h, StageManager sm)
        {
            if (SettingsOpen)
            {
                if (SettingsPanel.Draw(w, h)) SettingsOpen = false;
                return;
            }

            float width = Mathf.Min(w - 30f, 434f);
            const float height = 426f;
            var card = new Rect((w - width) * 0.5f, (h - height) * 0.5f, width, height);
            MenuStyle.Panel(card, pause: true);
            MenuStyle.DialogTitle(new Rect(card.x, card.y + 22f, width, 52f), "PAUSED", 40);
            var station = Chapter2.Ch2Station.Instance;
            string location = station != null ? $"CHAPTER 2  ·  ROOM {station.RoomNumber}" : StageShortTitle(sm.stageTitle).ToUpperInvariant();
            MenuStyle.Text(new Rect(card.x + 24f, card.y + 74f, width - 48f, 18f), location, UIKit.Face.Heavy, 13, MenuStyle.Kicker, 0.08f);
            float x = card.x + 35f, bw = width - 70f, y = card.y + 114f;
            if (PauseAction(sm, 0, new Rect(x, y, bw, 52f), "Resume", 0, 21)) return;
            y += 52f + 9f;
            if (PauseAction(sm, 1, new Rect(x, y, bw, 47f), "Restart from Checkpoint", 1, 16)) return;
            y += 47f + 9f;
            if (PauseAction(sm, 2, new Rect(x, y, bw, 47f), station != null ? "Restart Room" : "Restart Stage", 2, 16)) return;
            y += 47f + 9f;
            if (PauseAction(sm, 3, new Rect(x, y, bw, 47f), "Settings", 3, 16)) return;
            y += 47f + 9f;
            PauseAction(sm, 4, new Rect(x, y, bw, 47f), "Main Menu", 0, 16);
        }

        static bool PauseAction(StageManager sm, int item, Rect rect, string label, int cut, int fontSize, string sub = null)
        {
            if (Event.current.type == EventType.MouseMove && rect.Contains(Event.current.mousePosition)) sm.PauseSelection = item;
            if (!MenuStyle.Button(rect, label, sm.PauseSelection == item, cut, primary: item == 0, size: fontSize, sub: sub)) return false;
            sm.PauseSelection = item;
            Sfx.PlayMenu(SfxId.Plate, 0.5f);
            sm.ChoosePauseItem(item);
            return true;
        }

        void DrawComplete(float w, float h, StageManager sm)
        {
            MenuStyle.ShadowAlpha = 0.8f; // transparent over the live game
            float width = Mathf.Min(w - 36f, 740f);
            var box = new Rect((w - width) * 0.5f, h * 0.20f, width, 330f);
            MenuStyle.Panel(box);
            MenuStyle.Text(new Rect(box.x, box.y + 34, box.width, 12), "STAGE " + sm.stageNumber + " · COMPLETE", UIKit.Face.Heavy, 10, MenuStyle.W50, 0.3f, TextAnchor.UpperCenter);
            MenuStyle.Text(new Rect(box.x, box.y + 54, box.width, 48), sm.completeTitle.ToUpperInvariant(), UIKit.Face.Display, Mathf.RoundToInt(Mathf.Min(38f, width / 13f)), 1f, 0.02f, TextAnchor.UpperCenter);
            UIKit.Text(new Rect(box.x + 60, box.y + 118, box.width - 120, 120), ControlWords.Instruction(sm.completeText), UIKit.Style(UIKit.Face.Body, 17, MenuStyle.White(0.9f), TextAnchor.UpperCenter, true));
            int m = Mathf.FloorToInt(sm.StageTime / 60f), sec = Mathf.FloorToInt(sm.StageTime % 60f);
            MenuStyle.DashedLine(box.x + 60, box.xMax - 60, box.yMax - 70, MenuStyle.W25);
            MenuStyle.Text(new Rect(box.x, box.yMax - 56, box.width, 18), $"TIME  {m}:{sec:00}      ·      RESPAWNS  {sm.Deaths}", UIKit.Face.Heavy, 12, MenuStyle.W80, 0.2f, TextAnchor.UpperCenter);
            bool last = sm.isFinalStage || !GameFlow.HasNext(sm.stageNumber);
            int left = Mathf.CeilToInt(sm.AutoContinueLeft);
            string next = last ? "Heading home" : "Next: Stage " + (sm.stageNumber + 1);
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
            MenuStyle.Text(new Rect(0, box.yMax + 30, w, 16), (next + (left > 0 ? "  in " + left + "…" : "…")).ToUpperInvariant(), UIKit.Face.Heavy, 13, pulse, 0.3f, TextAnchor.UpperCenter);
            MenuStyle.Text(new Rect(0, box.yMax + 56, w, 14), ControlWords.Touch ? "Tap to go now" : "Tap or press Space to go now", UIKit.Face.Body, 12, MenuStyle.W50, 0f, TextAnchor.UpperCenter);
            MenuStyle.ShadowAlpha = 0.35f;
        }
    }
}