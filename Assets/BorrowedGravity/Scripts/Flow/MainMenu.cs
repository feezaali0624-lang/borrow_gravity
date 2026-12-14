using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity
{
    /// <summary>Title screen, chapter map and solo campaign launch.</summary>
    public class MainMenu : MonoBehaviour
    {
        public HudIcons icons;
        public Transform orbitTarget;
        public float orbitSpeed = 4f;
        public float orbitRadius = 34f;
        public float orbitHeight = 10f;
        [Tooltip("How soft the orbiting scene behind the menu is (0 = sharp, 1 = very blurred).")]
        [Range(0f, 1f)] public float backgroundBlur = 0.5f;

        enum Row { Play, Controls, Settings, Credits, Quit }
        static readonly Row[] Rows = { Row.Play, Row.Controls, Row.Settings, Row.Credits, Row.Quit };
        enum Overlay { None, ChapterMap, Controls, Quit, Launch, Settings, Credits }

        static readonly (string name, string hint, int diff)[] Stages =
        {
            ("1 · The Wreck Field", "Our engine is dead. Reach the station.", 1),
            ("2 · The Broken Station", "Find the engine core.", 2),
            ("3 · The Collapse", "Get the core back to the ship — fast.", 3),
            ("4 · Event Horizon", "Reach the ship before the light goes out.", 4),
            ("5 · The Repair Bay", "Fix the engine's wiring.", 5),
            ("6 · Ship Graveyard", "Cross the graveyard to the reactor parts.", 6),
            ("7 · Engine Online", "Beat the Warden. Fit the reactor parts. Start the engine.", 7),
        };
        int row, chapter;
        bool quitSelected;
        int stage;
        bool cutscene = true;
        Overlay overlay;
        float angle, introFade = 1f, launchStart;

        void Awake() => useGUILayout = false; // no GUILayout here: skip IMGUI's extra layout pass every frame

        void Start()
        {
            Time.timeScale = 1f;
            GameFlow.PlayerCount = 1;
            DevCommandLine();
            Sfx.SetLoop(LoopId.Ambience, true, 0.35f);
            Sfx.SetLoop(LoopId.Music, true, 0.8f);
        }

        // ---------- soft background: the orbit camera renders small, it's blurred and drawn behind the menu ----------

        Camera sceneCam;
        RenderTexture sceneTex, softTex;

        void SetupBlur()
        {
            if (backgroundBlur <= 0f || sceneCam != null) return;
            sceneCam = Camera.main;
            if (sceneCam == null) return;
            int w = Mathf.Max(64, Screen.width / 2), h = Mathf.Max(64, Screen.height / 2);
            sceneTex = new RenderTexture(w, h, 24) { name = "MenuScene" };
            sceneCam.targetTexture = sceneTex;
            // something still has to clear the screen behind the GUI
            var clear = new GameObject("MenuScreenClear").AddComponent<Camera>();
            clear.cullingMask = 0;
            clear.clearFlags = CameraClearFlags.SolidColor;
            clear.backgroundColor = Color.black;
            clear.depth = sceneCam.depth - 1f;
        }

        void BlurScene()
        {
            if (sceneTex == null) return;
            // each bilinear halving averages 2x2 pixels: more halvings = softer
            int steps = Mathf.Clamp(Mathf.RoundToInt(backgroundBlur * 4f), 1, 4);
            int w = sceneTex.width, h = sceneTex.height;
            var cur = sceneTex;
            var temps = new System.Collections.Generic.List<RenderTexture>();
            for (int i = 0; i < steps; i++)
            {
                w = Mathf.Max(8, w / 2); h = Mathf.Max(8, h / 2);
                var next = RenderTexture.GetTemporary(w, h, 0);
                Graphics.Blit(cur, next);
                temps.Add(next);
                cur = next;
            }
            for (int i = 0; i < steps - 1; i++)
            {
                w *= 2; h *= 2;
                var next = RenderTexture.GetTemporary(w, h, 0);
                Graphics.Blit(cur, next);
                temps.Add(next);
                cur = next;
            }
            if (softTex == null || softTex.width != w || softTex.height != h)
            {
                if (softTex != null) { softTex.Release(); Destroy(softTex); }
                softTex = new RenderTexture(w, h, 0) { filterMode = FilterMode.Bilinear, name = "MenuSoft" };
            }
            Graphics.Blit(cur, softTex);
            foreach (var t in temps) RenderTexture.ReleaseTemporary(t);
            RenderTexture.active = null;
        }

        // last frame's render, blurred before this frame's GUI (blitting inside OnGUI would steal its target)
        void LateUpdate() => BlurScene();

        void OnDestroy()
        {
            if (sceneCam != null) sceneCam.targetTexture = null;
            if (sceneTex != null) { sceneTex.Release(); Destroy(sceneTex); }
            if (softTex != null) { softTex.Release(); Destroy(softTex); }
        }

        // ---------- splash: the title on black once per launch, before the menu ----------

        static bool splashDone;
        float splashStart = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSplash() => splashDone = false;

        bool SplashShowing => !splashDone;

        /// <summary>Runs the splash; true while it is up (the menu takes no input then). Any key / tap skips it.</summary>
        bool UpdateSplash()
        {
            if (!SplashShowing) return false;
            if (splashStart < 0f) splashStart = Time.unscaledTime;
            float t = Time.unscaledTime - splashStart;
            bool skip = t > 0.4f && ((Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                        || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                        || (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame));
            // a key or tap during the studio card jumps to the title; during the title it opens the menu
            if (skip && t < LogoSeconds) { splashStart = Time.unscaledTime - LogoSeconds; return true; }
            if (t >= LogoSeconds + TitleSeconds || skip) { splashDone = true; introFade = 1f; return false; }
            return true;
        }

        // the opening: studio card (as supplied, on black), then the game's title over the orbit art, then the menu
        const float LogoSeconds = 3.4f, TitleSeconds = 3.2f;
        static Texture2D studioLogo;

        void DrawSplash(float w, float h)
        {
            float t = Time.unscaledTime - splashStart;
            if (t < LogoSeconds)
            {
                float a = Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01((LogoSeconds - t) / 0.7f);
                UIKit.Fill(new Rect(0, 0, w, h), Color.black);
                if (studioLogo == null) studioLogo = Resources.Load<Texture2D>("Splash/StudioLogo");
                if (studioLogo != null && Event.current.type == EventType.Repaint)
                {
                    var keep = GUI.color; GUI.color = new Color(1f, 1f, 1f, a);
                    GUI.DrawTexture(new Rect(0, 0, w, h), studioLogo, ScaleMode.ScaleToFit);
                    GUI.color = keep;
                }
                return;
            }
            float tt = t - LogoSeconds;
            float b = Mathf.Clamp01(tt / 0.8f) * Mathf.Clamp01((TitleSeconds - tt) / 0.6f);
            var screen = new Rect(0, 0, w, h);
            UIKit.Fill(screen, new Color(0.03f, 0.08f, 0.14f));
            if (MenuStyle.HasOrbitalArt && Event.current.type == EventType.Repaint)
            {
                var keep = GUI.color; GUI.color = new Color(1f, 1f, 1f, b);
                MenuStyle.OrbitBackdrop(screen);
                GUI.color = keep;
            }
            int size = Mathf.RoundToInt(Mathf.Min(w * 0.12f, 110f));
            float y = h * 0.5f - size;
            var shadow = new Color(0.03f, 0.086f, 0.157f, 0.63f * b);
            MenuStyle.Text(new Rect(0, y + size * 0.06f, w, size), "BORROW", UIKit.Face.Display, size, shadow);
            MenuStyle.Text(new Rect(0, y + size * 0.92f, w, size), "GRAVITY", UIKit.Face.Display, size, shadow);
            MenuStyle.Text(new Rect(0, y, w, size), "BORROW", UIKit.Face.Display, size, b);
            MenuStyle.Text(new Rect(0, y + size * 0.86f, w, size), "GRAVITY", UIKit.Face.Display, size, b);
            MenuStyle.Text(new Rect(0, y + size * 1.9f, w, 18f), "A GRAVITY ADVENTURE", UIKit.Face.Heavy, 14, new Color(0.61f, 0.92f, 0.95f, b), 0.16f);
        }

        void Update()
        {
            if (UpdateSplash()) return;
            if (!MenuStyle.HasOrbitalArt) SetupBlur();
            var cam = Camera.main;
            if (!MenuStyle.HasOrbitalArt && cam != null && orbitTarget != null)
            {
                angle += orbitSpeed * Time.deltaTime;
                float a = angle * Mathf.Deg2Rad;
                cam.transform.position = orbitTarget.position + new Vector3(Mathf.Sin(a) * orbitRadius, orbitHeight, -Mathf.Cos(a) * orbitRadius);
                cam.transform.LookAt(orbitTarget.position + Vector3.up * 2f);
                // frame the set on the left (under the title) so the menu column on the right sits over open sky
                cam.transform.position += cam.transform.right * 9f + cam.transform.up * 1.5f;
            }
            introFade = Mathf.MoveTowards(introFade, 0f, Time.deltaTime);

            if (overlay == Overlay.Launch)
            {
                if (Time.unscaledTime - launchStart > 2.2f) { overlay = Overlay.None; StartGameNow(); }
                return;
            }
            if (overlay == Overlay.Settings)
            {
                if (SettingsPanel.HandleKeys()) CloseOverlay();
                return;
            }
            if (overlay == Overlay.ChapterMap)
            {
                if (PlayerKeys.Pressed(Key.Escape)) { CloseOverlay(); return; }
                if (PlayerKeys.Pressed(Key.Tab)) chapter = 1 - chapter;
                if (chapter == 0)
                {
                    if (PlayerKeys.Pressed(Key.A) || PlayerKeys.Pressed(Key.LeftArrow)) ChangeStage(-1);
                    if (PlayerKeys.Pressed(Key.D) || PlayerKeys.Pressed(Key.RightArrow)) ChangeStage(1);
                    if (PlayerKeys.Pressed(Key.W) || PlayerKeys.Pressed(Key.UpArrow)) ChangeStage(-1);
                    if (PlayerKeys.Pressed(Key.S) || PlayerKeys.Pressed(Key.DownArrow)) ChangeStage(1);
                }
                if (Confirm() && CanStart) StartGame();
                return;
            }
            if (overlay == Overlay.Quit)
            {
                if (PlayerKeys.Pressed(Key.Escape)) { CloseOverlay(); return; }
                if (PlayerKeys.Pressed(Key.LeftArrow) || PlayerKeys.Pressed(Key.A)) quitSelected = false;
                if (PlayerKeys.Pressed(Key.RightArrow) || PlayerKeys.Pressed(Key.D)) quitSelected = true;
                if (Confirm())
                {
                    if (quitSelected) Quit();
                    else CloseOverlay();
                }
                return;
            }
            if (overlay != Overlay.None)
            {
                if (PlayerKeys.Pressed(Key.Escape) || Confirm()) CloseOverlay();
                return;
            }
            if (PlayerKeys.Pressed(Key.W) || PlayerKeys.Pressed(Key.UpArrow)) Move(-1);
            if (PlayerKeys.Pressed(Key.S) || PlayerKeys.Pressed(Key.DownArrow)) Move(1);
            if (Confirm()) Activate(Rows[row]);
        }

        static bool Confirm() => PlayerKeys.Pressed(Key.Enter) || PlayerKeys.Pressed(Key.Space) || PlayerKeys.Pressed(Key.NumpadEnter);

        void Move(int d)
        {
            row = (row + d + Rows.Length) % Rows.Length;
            Sfx.PlayMenu(SfxId.Tick, 0.5f);
        }

        void ChangeStage(int delta)
        {
            stage = (stage + delta + Stages.Length) % Stages.Length;
            Sfx.PlayMenu(SfxId.Tick, 0.6f, 1.2f);
        }

        bool CanStart => chapter == 0 ? stage < GameFlow.Unlocked : GameFlow.HasChapterTwo;

        void Activate(Row r)
        {
            Sfx.PlayMenu(SfxId.Plate, 0.6f);
            switch (r)
            {
                case Row.Play: overlay = Overlay.ChapterMap; break;
                case Row.Controls: overlay = Overlay.Controls; break;
                case Row.Settings: overlay = Overlay.Settings; break;
                case Row.Credits: overlay = Overlay.Credits; break;
                case Row.Quit: quitSelected = false; overlay = Overlay.Quit; break;
            }
        }

        void CloseOverlay()
        {
            overlay = Overlay.None;
            Sfx.PlayMenu(SfxId.Plate, 0.5f);
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void BorrowGravityQuit();
#endif

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_WEBGL
            BorrowGravityQuit();
#else
            Application.Quit();
#endif
        }

        // ---------- drawing ----------

        void OnGUI()
        {
            UIKit.Begin();
            float w = UIKit.Width, h = UIKit.Height;
            if (SplashShowing && splashStart >= 0f) { DrawSplash(w, h); return; }
            var screen = new Rect(0, 0, w, h);
            if (MenuStyle.HasOrbitalArt) MenuStyle.OrbitBackdrop(screen);
            else if (softTex != null && Event.current.type == EventType.Repaint) GUI.DrawTexture(screen, softTex);

            bool menuLive = overlay == Overlay.None;
            DrawTitle(w, h, menuLive);
            if (!menuLive) { MenuStyle.BlurredBackdrop(screen); MenuStyle.Backdrop(screen); }
            if (overlay == Overlay.ChapterMap) DrawChapterMap(w, h);
            else if (overlay == Overlay.Controls) DrawControls(w, h);
            else if (overlay == Overlay.Credits) DrawCredits(w, h);
            else if (overlay == Overlay.Quit) DrawQuit(w, h);
            else if (overlay == Overlay.Launch) DrawLaunch(w, h);
            else if (overlay == Overlay.Settings) { if (SettingsPanel.Draw(w, h)) CloseOverlay(); }
            if (introFade > 0f) UIKit.Fill(screen, new Color(0, 0, 0, introFade));
        }

        static readonly string[] MenuLabels = { "Play", "How to Play", "Options", "Credits", "Quit" };

        // Layout from the HTML design (borrow-gravity-all-ui): 1 css px at 720p = 780/720 reference units.
        bool keyboardFocus;
        static readonly float[] MenuWidths = { 208f, 208f, 203f, 208f, 196f };
        static readonly int[] MenuShapes = { 4, 0, 1, 2, 3 }; // primary, cut-a, cut-b, cut-c, cut-d

        void DrawTitle(float w, float h, bool live)
        {
            float panelW = Mathf.Clamp(w * 0.27f, 277f, 416f);
            float x = Mathf.Clamp(w * 0.079f, 20f, 173f);
            var ev = Event.current;
            if (ev.type == EventType.KeyDown) keyboardFocus = true;
            else if (ev.type == EventType.MouseMove || ev.type == EventType.MouseDown) keyboardFocus = false;
            int size = Mathf.RoundToInt(Mathf.Clamp(w * 0.0487f, 42f, 91f));
            float headerH = size * 1.79f + 18f + 14f, menuH = 52f + 16f + 4f * 48f + 4f * 10f;
            float top = (h - (headerH + 51f + menuH)) * 0.5f;
            var keep = MenuStyle.ShadowAlpha;
            MenuStyle.ShadowAlpha = 0f;
            var shadow = new Color(0.03f, 0.086f, 0.157f, 0.63f);
            float line2 = top + size * 0.96f;
            foreach (var (word, y) in new[] { ("BORROW", top), ("GRAVITY", line2) })
            {
                MenuStyle.Text(new Rect(x, y + size * 0.065f, panelW, size), word, UIKit.Face.Display, size, shadow, -0.06f);
                MenuStyle.Text(new Rect(x, y, panelW, size), word, UIKit.Face.Display, size, MenuStyle.Ink, -0.06f);
            }
            MenuStyle.ShadowAlpha = keep;
            float tagY = line2 + size * 0.83f + 18f;
            MenuStyle.Text(new Rect(x, tagY, panelW, 14f), "A GRAVITY ADVENTURE", UIKit.Face.Heavy, 13, MenuStyle.Muted, 0.12f);

            float by = tagY + 14f + 51f;
            for (int i = 0; i < Rows.Length; i++)
            {
                float bw = MenuWidths[i], bh = i == 0 ? 52f : 48f;
                var button = new Rect(x + (panelW - bw) * 0.5f, by, bw, bh);
                if (live && button.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseMove) row = i;
                if (MenuStyle.Button(button, MenuLabels[i], live && row == i && keyboardFocus, primary: i == 0, enabled: live, size: i == 0 ? 21 : 16, shape: MenuShapes[i]))
                {
                    row = i;
                    Activate(Rows[i]);
                }
                by += bh + 10f + (i == 0 ? 16f : 0f);
            }
        }

        static Rect Modal(float w, float h, float width, float height)
        {
            var r = new Rect((w - width) * 0.5f, (h - height) * 0.5f, width, height);
            MenuStyle.Panel(r);
            return r;
        }

        static string StageTitle(int i) { var n = Stages[i].name; int dot = n.IndexOf('·'); return dot >= 0 ? n.Substring(dot + 1).Trim() : n; }

        static readonly Color LevelNumber = new Color(1f, 0.84f, 0.62f), StateText = new Color(0.82f, 0.89f, 0.92f), CurrentOutline = new Color(0.55f, 0.91f, 0.93f);

        /// <summary>The level select as a game screen, not a web dialog: the level list on the left over the dimmed
        /// world, the chosen level large on the right with its Start button. Small screens keep the old card.</summary>
        void DrawChapterMap(float w, float h)
        {
            if (w < 900f || h < 520f) { DrawChapterMapCard(w, h); return; }
            float left = Mathf.Clamp(w * 0.079f, 20f, 173f), top = Mathf.Max(30f, h * 0.09f);
            float listW = Mathf.Clamp(w * 0.3f, 330f, 430f);
            var ink = new Color(0.89f, 0.94f, 0.96f);

            MenuStyle.Text(new Rect(left, top, listW + 200f, 56f), chapter == 0 ? "CHAPTER 1" : "CHAPTER 2", UIKit.Face.Display, 50, MenuStyle.Ink, -0.04f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(left + 2f, top + 58f, listW, 18f), chapter == 0 ? "THE SHATTERED ORBIT" : "THE STATION", UIKit.Face.Heavy, 13,
                new Color(0.61f, 0.92f, 0.95f), 0.14f, TextAnchor.MiddleLeft);
            // chapter switch: small arrows beside the title instead of two big tabs
            var other = new Rect(left + listW - 120f, top + 8f, 120f, 40f);
            if (MenuStyle.Button(other, chapter == 0 ? "Chapter 2 ›" : "‹ Chapter 1", cut: chapter == 0 ? 1 : 3, size: 14)) chapter = 1 - chapter;

            float y = top + 100f;
            if (chapter == 0)
            {
                float rowH = Mathf.Clamp((h - y - 120f) / Stages.Length - 8f, 38f, 52f);
                for (int i = 0; i < Stages.Length; i++)
                {
                    bool unlocked = i < GameFlow.Unlocked, current = stage == i;
                    var tile = new Rect(left + (current ? 18f : 0f), y + i * (rowH + 8f), listW, rowH);
                    bool hover = tile.Contains(Event.current.mousePosition);
                    MenuStyle.Tile(tile, 1, primary: current && unlocked, lit: hover, muted: !unlocked, shapeOverride: current ? 4 : 1);
                    var label = new Rect(tile.x + 16f, tile.y - 2f, tile.width - 32f, tile.height - 5f);
                    MenuStyle.Text(label, (i + 1).ToString("00"), UIKit.Face.Display, 14, LevelNumber, 0f, TextAnchor.MiddleLeft);
                    MenuStyle.Text(new Rect(label.x + 36f, label.y, label.width - 36f, label.height), StageTitle(i).ToUpperInvariant(), UIKit.Face.Display, 16, MenuStyle.Ink, 0.01f, TextAnchor.MiddleLeft);
                    if (!unlocked) MenuStyle.Text(label, "LOCKED", UIKit.Face.Heavy, 11, StateText, 0.03f, TextAnchor.MiddleRight);
                    if (MenuStyle.Click(tile)) { stage = i; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
                }
            }
            else
            {
                var tile = new Rect(left + 18f, y, listW, 50f);
                MenuStyle.Tile(tile, 1, primary: GameFlow.HasChapterTwo, muted: !GameFlow.HasChapterTwo, shapeOverride: 4);
                var label = new Rect(tile.x + 16f, tile.y - 2f, tile.width - 32f, tile.height - 5f);
                MenuStyle.Text(label, "01", UIKit.Face.Display, 14, LevelNumber, 0f, TextAnchor.MiddleLeft);
                MenuStyle.Text(new Rect(label.x + 36f, label.y, label.width - 36f, label.height), "THE STATION", UIKit.Face.Display, 16, MenuStyle.Ink, 0.01f, TextAnchor.MiddleLeft);
                if (!GameFlow.HasChapterTwo) MenuStyle.Text(label, "LOCKED", UIKit.Face.Heavy, 11, StateText, 0.03f, TextAnchor.MiddleRight);
            }

            // the chosen level, big, on the right
            float rx = left + listW + Mathf.Max(60f, w * 0.06f), rw = Mathf.Min(w - rx - left, 560f);
            float ry = h * 0.42f;
            string number = chapter == 0 ? "STAGE " + (stage + 1).ToString("00") : "STAGE 01";
            string name = chapter == 0 ? StageTitle(stage).ToUpperInvariant() : "THE STATION";
            string line = chapter == 0 ? Stages[stage].hint : "Fight through six station zones and recover the missile.";
            MenuStyle.Text(new Rect(rx, ry, rw, 18f), number, UIKit.Face.Heavy, 14, MenuStyle.Kicker, 0.16f, TextAnchor.MiddleLeft);
            int size = Mathf.RoundToInt(Mathf.Clamp(w * 0.034f, 34f, 60f));
            MenuStyle.Text(new Rect(rx, ry + 24f, rw, size + 10f), name, UIKit.Face.Display, size, MenuStyle.Ink, -0.03f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(rx, ry + 34f + size, rw, 24f), line, UIKit.Face.Body, 19, ink, 0f, TextAnchor.MiddleLeft);
            if (!CanStart)
                MenuStyle.Text(new Rect(rx, ry + 66f + size, rw, 20f), chapter == 0 ? "Finish the stage before it to unlock this one." : "Chapter 2 is not in this build yet.",
                    UIKit.Face.Body, 16, StateText, 0f, TextAnchor.MiddleLeft);
            if (MenuStyle.Button(new Rect(rx, ry + 104f + size, 220f, 58f), "Play", primary: true, enabled: CanStart, size: 24)) StartGame();

            if (MenuStyle.Button(new Rect(left, h - 30f - 44f, 130f, 44f), "Back", cut: 3, size: 17)) CloseOverlay();
        }

        void DrawChapterMapCard(float w, float h)
        {
            bool narrow = w < 590f;
            int columns = narrow ? 1 : 2;
            var r = Modal(w, h, Mathf.Min(w - 26f, 884f), narrow ? 690f : 640f);
            float pad = 35f, x = r.x + pad, inner = r.width - pad * 2f, y = r.y + pad;
            MenuStyle.DialogTitle(new Rect(x, y, inner, 46f), "CHAPTER MAP", 45, TextAnchor.MiddleLeft);
            y += 46f + 19f;
            float tabWidth = (inner - 11f) * 0.5f;
            if (MenuStyle.Button(new Rect(x, y, tabWidth, 50f), "Chapter 1", focused: chapter == 0, primary: chapter == 0, size: 19)) chapter = 0;
            if (MenuStyle.Button(new Rect(x + tabWidth + 11f, y, tabWidth, 50f), "Chapter 2", focused: chapter == 1, cut: 0, primary: chapter == 1, size: 17)) chapter = 1;
            y += 50f + 18f;
            MenuStyle.Text(new Rect(x, y, inner, 14f), chapter == 0 ? "THE SHATTERED ORBIT" : "THE STATION", UIKit.Face.Heavy, 12,
                new Color(0.61f, 0.92f, 0.95f), 0.12f, TextAnchor.MiddleLeft);
            y += 26f;
            if (chapter == 0)
            {
                if (MenuStyle.Button(new Rect(x, y + 8f, 48f, 42f), "‹", cut: 3, size: 22)) ChangeStage(-1);
                if (MenuStyle.Button(new Rect(x + inner - 48f, y + 8f, 48f, 42f), "›", cut: 1, size: 22)) ChangeStage(1);
                MenuStyle.Text(new Rect(x, y, inner, 14f), "STAGE", UIKit.Face.Heavy, 12, MenuStyle.Kicker, 0.12f);
                MenuStyle.Text(new Rect(x, y + 18f, inner, 22f), Stages[stage].name, UIKit.Face.Heavy, 18, new Color(0.89f, 0.94f, 0.96f));
                MenuStyle.Text(new Rect(x, y + 46f, inner, 20f), Stages[stage].hint, UIKit.Face.Body, 17, MenuStyle.Muted);
                y += 86f;

                float gap = 9f, routeWidth = (inner - gap * (columns - 1)) / columns, rowH = 56f;
                for (int i = 0; i < Stages.Length; i++)
                {
                    bool unlocked = i < GameFlow.Unlocked, current = stage == i;
                    var tile = new Rect(x + (i % columns) * (routeWidth + gap), y + i / columns * (rowH + 13f), routeWidth, rowH);
                    bool hover = tile.Contains(Event.current.mousePosition);
                    MenuStyle.Tile(tile, i % 4, primary: current && unlocked, lit: hover, muted: !unlocked || (!current && false), shapeOverride: current && unlocked ? 4 : i % 4);
                    var label = new Rect(tile.x + 14f, tile.y - 2f, tile.width - 28f, tile.height - 5f);
                    MenuStyle.Text(label, (i + 1).ToString("00"), UIKit.Face.Display, 13, LevelNumber, 0f, TextAnchor.MiddleLeft);
                    MenuStyle.Text(new Rect(label.x + 32f, label.y, label.width - 32f, label.height), StageTitle(i).ToUpperInvariant(), UIKit.Face.Display, 15, MenuStyle.Ink, 0.01f, TextAnchor.MiddleLeft);
                    MenuStyle.Text(label, unlocked ? "AVAILABLE" : "LOCKED", UIKit.Face.Heavy, 11, StateText, 0.03f, TextAnchor.MiddleRight);
                    if (current && Event.current.type == EventType.Repaint)
                        GUI.DrawTexture(new Rect(tile.x - 2f, tile.y - 2f, tile.width + 4f, tile.height + 4f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, CurrentOutline, 1f, 0f);
                    if (MenuStyle.Click(tile)) { stage = i; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
                }
            }
            else
            {
                MenuStyle.Text(new Rect(x, y, inner, 14f), "STAGE", UIKit.Face.Heavy, 12, MenuStyle.Kicker, 0.12f);
                MenuStyle.Text(new Rect(x, y + 18f, inner, 22f), "1 · The Station", UIKit.Face.Heavy, 18, new Color(0.89f, 0.94f, 0.96f));
                MenuStyle.Text(new Rect(x, y + 46f, inner, 20f), "Fight through six station zones and recover the missile.", UIKit.Face.Body, 17, MenuStyle.Muted);
                y += 86f;
                var chapterStage = new Rect(x, y, (inner - 9f) * 0.5f, 56f);
                MenuStyle.Tile(chapterStage, 0, primary: GameFlow.HasChapterTwo, muted: !GameFlow.HasChapterTwo, shapeOverride: 4);
                var label = new Rect(chapterStage.x + 14f, chapterStage.y - 2f, chapterStage.width - 28f, chapterStage.height - 5f);
                MenuStyle.Text(label, "01", UIKit.Face.Display, 13, LevelNumber, 0f, TextAnchor.MiddleLeft);
                MenuStyle.Text(new Rect(label.x + 32f, label.y, label.width - 32f, label.height), "THE STATION", UIKit.Face.Display, 15, MenuStyle.Ink, 0.01f, TextAnchor.MiddleLeft);
                MenuStyle.Text(label, GameFlow.HasChapterTwo ? "AVAILABLE" : "LOCKED", UIKit.Face.Heavy, 11, StateText, 0.03f, TextAnchor.MiddleRight);
            }
            if (!CanStart)
                MenuStyle.Text(new Rect(x, r.yMax - pad - 80f, inner, 20f), chapter == 0 ? "Complete the preceding stage to unlock this one." : "Chapter 2 is unavailable in this build.",
                    UIKit.Face.Body, 16, new Color(0.78f, 0.86f, 0.89f), 0f, TextAnchor.MiddleLeft);

            if (MenuStyle.Button(new Rect(x, r.yMax - pad - 44f, 130f, 44f), "Back", cut: 3, size: 17)) CloseOverlay();
            if (MenuStyle.Button(new Rect(x + inner - 130f, r.yMax - pad - 48f, 130f, 48f), "Start", primary: true, enabled: CanStart, size: 21)) StartGame();
        }


        void DrawCredits(float w, float h)
        {
            var r = Modal(w, h, Mathf.Min(w - 26f, 485f), 250f);
            float x = r.x + 35f, inner = r.width - 70f;
            MenuStyle.DialogTitle(new Rect(x, r.y + 35f, inner, 46f), "CREDITS", 45, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(x, r.y + 96f, inner, 24f), "Borrow Gravity", UIKit.Face.Body, 17, MenuStyle.Muted, 0f, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(x, r.y + 122f, inner, 24f), "Games by Genius", UIKit.Face.Body, 17, MenuStyle.Muted, 0f, TextAnchor.MiddleLeft);
            if (MenuStyle.Button(new Rect(x, r.yMax - 35f - 52f, 208f, 52f), "Back", true, primary: true, size: 21)) CloseOverlay();
        }

        void DrawControls(float w, float h)
        {
            var r = Modal(w, h, Mathf.Min(w - 26f, 659f), 624f);
            float x = r.x + 35f, inner = r.width - 70f, y = r.y + 35f;
            MenuStyle.DialogTitle(new Rect(x, y, inner, 46f), "HOW TO PLAY", 45, TextAnchor.MiddleLeft);
            y += 54f;
            y = GuideText(x, y, inner, null, "Cross floating platforms, reach checkpoints, and combine both powers to clear the route.");
            y = GuideText(x, y + 14f, inner, "A · Change gravity", "Gravity decides which way things fall. Near a marked zone, use Gravity to cycle that zone’s available directions and open a route.");
            y = GuideText(x, y + 14f, inner, "B · Freeze objects", "Face a marked object and tap Freeze to stop it falling. Hold the power and move to steer objects that can be steered.");
            y = GuideText(x, y + 14f, inner, "Keyboard", "WASD to move, mouse to look, Space to jump. E changes gravity and Q freezes. Esc pauses.");
            GuideText(x, y + 14f, inner, "Touch", "Use the joystick to move, drag to look, and tap Jump. Use Gravity or Freeze for your power.");
            if (MenuStyle.Button(new Rect(x, r.yMax - 35f - 52f, 208f, 52f), "Back", true, primary: true, size: 21)) CloseOverlay();
        }

        static float GuideText(float x, float y, float width, string title, string text)
        {
            if (title != null)
            {
                MenuStyle.Text(new Rect(x, y, width, 22f), title, UIKit.Face.Heavy, 17, MenuStyle.Ink, 0f, TextAnchor.MiddleLeft);
                y += 25f;
            }
            var st = UIKit.Style(UIKit.Face.Body, 17, MenuStyle.Muted, TextAnchor.UpperLeft, true);
            float hgt = st.CalcHeight(new GUIContent(text), width) * 1.08f;
            UIKit.Label(new Rect(x, y, width, hgt), text, st);
            return y + hgt;
        }

        void DrawQuit(float w, float h)
        {
            var r = Modal(w, h, Mathf.Min(w - 26f, 485f), 228f);
            float x = r.x + 35f, inner = r.width - 70f;
            MenuStyle.DialogTitle(new Rect(x, r.y + 35f, inner, 46f), "QUIT GAME?", 45, TextAnchor.MiddleLeft);
            MenuStyle.Text(new Rect(x, r.y + 96f, inner, 22f), "This will close Borrow Gravity.", UIKit.Face.Body, 17, MenuStyle.Muted, 0f, TextAnchor.MiddleLeft);
            var stay = new Rect(x, r.yMax - 35f - 52f, 130f, 48f);
            var quit = new Rect(x + inner - 130f, r.yMax - 35f - 52f, 130f, 52f);
            if (MenuStyle.Button(stay, "Stay", !quitSelected, 3, size: 17)) CloseOverlay();
            if (MenuStyle.Button(quit, "Quit", quitSelected, primary: true, size: 21)) Quit();
        }

        void DrawLaunch(float w, float h)
        {
            float cy = h * 0.5f - 50f;
            MenuStyle.Text(new Rect(0, cy, w, 12f), "LAUNCHING", UIKit.Face.Heavy, 10, MenuStyle.W50, 0.3f, TextAnchor.UpperCenter);
            MenuStyle.Text(new Rect(0, cy + 18f, w, 36f), (chapter == 1 ? "THE STATION" : Stages[stage].name.ToUpperInvariant()), UIKit.Face.Display, 28, 1f, 0.12f, TextAnchor.UpperCenter);
            float bw = Mathf.Min(w * 0.7f, 360f);
            var bar = new Rect((w - bw) * 0.5f, cy + 82f, bw, 3f);
            UIKit.Fill(bar, MenuStyle.White(MenuStyle.W25));
            float t = Mathf.Clamp01((Time.unscaledTime - launchStart) / 1.8f);
            t = 1f - (1f - t) * (1f - t); // ease
            UIKit.Fill(new Rect(bar.x, bar.y, bar.width * t, bar.height), MenuStyle.White(1f));
        }

        // ---------- starting ----------

        /// <summary>Show "Launching …" with its loading bar, then start.</summary>
        void StartGame()
        {
            if (overlay == Overlay.Launch) return;
            GameFlow.PlayerCount = 1;
            overlay = Overlay.Launch;
            launchStart = Time.unscaledTime;
            Sfx.Play(SfxId.Checkpoint, 0.6f);
        }

        void StartGameNow()
        {
            if (chapter == 1) GameFlow.StartChapterTwo();
            else if (stage == 0 && cutscene) GameFlow.StartNewGame();
            else GameFlow.LoadStage(stage + 1);
        }

        void DevCommandLine()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-bgnocut") cutscene = false;
                else if (args[i] == "-bgstage" && i + 1 < args.Length && int.TryParse(args[i + 1], out int requested))
                    stage = Mathf.Clamp(requested - 1, 0, Stages.Length - 1);
            }
        }
    }
}
