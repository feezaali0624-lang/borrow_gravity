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
            ("3 · The Collapse", "Get the core back to the ship before the station collapses.", 3),
            ("4 · Event Horizon", "Reach the ship before the light goes out.", 4),
            ("5 · The Repair Bay", "Fix the engine's wiring.", 5),
            ("6 · Ship Graveyard", "Cross the graveyard to the reactor parts.", 6),
            ("7 · Engine Online", "Beat the Warden. Fit the reactor parts. Start the engine.", 7),
        };
        int row, chapter;
        bool quitSelected;
        int stage, room;
        bool cutscene = true;
        Overlay overlay;
        float angle, introFade = 1f, launchStart;

        void Awake() => useGUILayout = false; // no GUILayout here: skip IMGUI's extra layout pass every frame

        void Start()
        {
            Time.timeScale = 1f;
            GameFlow.PlayerCount = 1;
            room = GameFlow.UnlockedRoom - 1;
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
                if (PlayerKeys.Pressed(Key.Tab)) chapter = (chapter + 1) % ChapterTabs.Length;
                if (ChapterPlayable(chapter))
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
            keyboardFocus = true;
            row = (row + d + Rows.Length) % Rows.Length;
            Sfx.PlayMenu(SfxId.Tick, 0.5f);
        }

        void ChangeStage(int delta)
        {
            if (chapter == 1)
            {
                int count = GameFlow.UnlockedRoom;
                room = (room + delta + count) % count;
            }
            else stage = (stage + delta + Stages.Length) % Stages.Length;
            Sfx.PlayMenu(SfxId.Tick, 0.6f, 1.2f);
        }

        bool CanStart => chapter == 0 ? stage < GameFlow.Unlocked : chapter == 1 && GameFlow.HasChapterTwo && room < GameFlow.UnlockedRoom;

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
            if (menuLive) DrawTitle(w, h);
            else { MenuStyle.BlurredBackdrop(screen); MenuStyle.Backdrop(screen); }
            if (overlay == Overlay.ChapterMap) DrawChapterMap(w, h);
            else if (overlay == Overlay.Controls) DrawControls(w, h);
            else if (overlay == Overlay.Credits) DrawCredits(w, h);
            else if (overlay == Overlay.Quit) DrawQuit(w, h);
            else if (overlay == Overlay.Launch) DrawLaunch(w, h);
            else if (overlay == Overlay.Settings) { if (SettingsPanel.Draw(w, h)) CloseOverlay(); }
            if (introFade > 0f) UIKit.Fill(screen, new Color(0, 0, 0, introFade));
        }

        static readonly string[] MenuLabels = { "Play", "How to Play", "Options", "Credits", "Quit" };

        bool keyboardFocus;
        static Texture2D orbit;
        static readonly Texture2D[] symbols = new Texture2D[6];

        // Small monochrome masks for the menu. Draw at 4x so diagonals stay smooth on high DPI screens.
        static Texture2D Symbol(int item)
        {
            if (symbols[item] != null) return symbols[item];
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2((x + 0.5f) / 4, (y + 0.5f) / 4);
                float Line(float ax, float ay, float bx, float by)
                {
                    var d = new Vector2(bx - ax, by - ay);
                    var v = p - new Vector2(ax, ay);
                    return (v - d * Mathf.Clamp01(Vector2.Dot(v, d) / d.sqrMagnitude)).magnitude;
                }
                float Ring(float a, float b, float r) => Mathf.Abs((p - new Vector2(a, b)).magnitude - r);
                float dist;
                switch (item)
                {
                    case 0: // play
                        dist = Mathf.Max(6f - p.x, p.x * 0.59f + Mathf.Abs(p.y - 12f) - 12f) + 1f;
                        break;
                    case 1: // open manual
                        float page = Mathf.Abs(p.x - 12f);
                        dist = Mathf.Min(Mathf.Min(Line(2, 4, 2, 19), Line(22, 4, 22, 19)), Line(12, 6, 12, 21));
                        float curve = 2.5f * Mathf.Pow(1 - page / 10, 2);
                        if (page <= 10.5f) dist = Mathf.Min(dist, Mathf.Min(Mathf.Abs(p.y - 4 - curve), Mathf.Abs(p.y - 19 - curve)));
                        break;
                    case 2: // adjustment sliders
                        dist = Mathf.Min(Ring(8, 7, 3), Ring(16, 17, 3));
                        if (Mathf.Abs(p.x - 8) > 3) dist = Mathf.Min(dist, Line(2, 7, 22, 7));
                        if (Mathf.Abs(p.x - 16) > 3) dist = Mathf.Min(dist, Line(2, 17, 22, 17));
                        break;
                    case 3: // crew
                        dist = Mathf.Min(Ring(9, 8, 4), p.y < 20 ? Ring(9, 21, 7) : 9);
                        if (p.x > 15) dist = Mathf.Min(dist, Mathf.Min(Ring(15, 8, 3.5f), p.y < 20 ? Ring(15, 20, 6.5f) : 9));
                        break;
                    case 4: // power
                        dist = Line(12, 2, 12, 11);
                        if (Mathf.Abs(p.x - 12) > 4 || p.y > 12) dist = Mathf.Min(dist, Ring(12, 13, 8.5f));
                        break;
                    default:
                        dist = Mathf.Min(Line(9, 5, 16, 12), Line(16, 12, 9, 19));
                        break;
                }
                tex.SetPixel(x, n - 1 - y, MenuStyle.White(Mathf.Clamp01((1.23f - dist) * 4f)));
            }
            tex.Apply(true, true);
            return symbols[item] = tex;
        }

        static void DrawLogo(float cx, float y, float width)
        {
            if (Event.current.type != EventType.Repaint) return;
            // A tilted orbital path passes behind the lettering.
            if (orbit == null)
            {
                const int n = 768;
                orbit = new Texture2D(n, n / 2, TextureFormat.RGBA32, true)
                    { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[n * n / 2];
                for (int j = 0; j < n / 2; j++)
                for (int i = 0; i < n; i++)
                {
                    float u = (i + 0.5f) / n - 0.5f, v = (j + 0.5f) / n - 0.25f;
                    float a = u / 0.48f, b = (v - u * 0.32f) / 0.128f;
                    float edge = Mathf.Abs(a * a + b * b - 1);
                    float glow = Mathf.Clamp01(1f - edge * 4f);
                    float line = Mathf.Clamp01((0.033f - edge) * 70f);
                    float dx = Mathf.Abs(u - 0.413f), dy = Mathf.Abs(v - 0.197f);
                    float star = Mathf.Clamp01(1f - 1000f * dx * dy - 19f * dx - 15f * dy);
                    pixels[j*n+i] = new Color(0.54f + star, 0.92f, 1, Mathf.Clamp01(line * 0.83f + glow * glow * 0.22f + star * 2.4f));
                }
                orbit.SetPixels32(pixels);
                orbit.Apply(true, true);
            }
            GUI.DrawTexture(new Rect(cx - width * 0.62f, y - 0.09f * width, width * 1.24f, width * 0.62f), orbit);
            float keep = MenuStyle.ShadowAlpha;
            MenuStyle.ShadowAlpha = 0;
            for (int line = 0; line < 2; line++)
            {
                string word = line == 0 ? "BORROW" : "GRAVITY";
                int size = Mathf.RoundToInt(width * (line == 0 ? 0.224f : 0.241f));
                var rect = new Rect(cx - width * 0.52f, y + line * width * 0.195f, width * 1.04f, size);
                var face = line == 0 ? Color.white : new Color(0.48f, 0.96f, 1f);
                var depth = line == 0 ? new Color(0.42f, 0.52f, 0.75f) : new Color(0.06f, 0.43f, 0.68f);
                MenuStyle.Text(rect, word, UIKit.Face.Display, size, new Color(0.045f, 0.045f, 0.14f), -0.035f, yOffset: size * 0.11f);
                MenuStyle.Text(rect, word, UIKit.Face.Display, size, depth, -0.035f, yOffset: size * 0.055f);
                MenuStyle.Text(rect, word, UIKit.Face.Display, size, face, -0.035f);
            }
            MenuStyle.ShadowAlpha = keep;
        }

        void DrawTitle(float w, float h)
        {
            float width = Mathf.Min(w * 0.78f, Mathf.Clamp(w * 0.32f, 342f, 432f));
            float cx = w < 730f ? w / 2f : Mathf.Max(width * 0.64f, Mathf.Min(405f, w * 0.249f));
            float bw = Mathf.Min(width * 0.82f, 342f);
            float top = (h - width * 0.41f - 401f) * 0.5f;
            DrawLogo(cx, top, width);
            float y = top + width * 0.41f + 57f;
            var ev = Event.current;
            if (ev.type == EventType.MouseMove || ev.type == EventType.MouseDown) keyboardFocus = false;
            for (int i = 0; i < Rows.Length; i++)
            {
                bool play = i == 0;
                var r = new Rect(cx - bw * 0.5f, y, bw, play ? 70f : 54f);
                bool hover = r.Contains(ev.mousePosition);
                if (hover && ev.type == EventType.MouseMove) row = i;
                bool lit = keyboardFocus ? row == i : hover;
                var surface = r;
                if (lit) surface.y -= 2f;
                if (play) MenuStyle.ActionSurface(surface, lit);
                else MenuStyle.Tile(surface, lit: lit);
                if (keyboardFocus && lit) MenuStyle.FocusRing(surface);
                if (ev.type == EventType.Repaint)
                {
                    float cy = surface.center.y;
                    var color = play ? MenuStyle.ActionInk : MenuStyle.Kicker;
                    float icon = play ? 29 : 23;
                    GUI.DrawTexture(new Rect(r.x + 31 - icon/2, cy - icon/2, icon, icon), Symbol(i), ScaleMode.StretchToFill, true, 0, color, 0, 0);
                    GUI.DrawTexture(new Rect(r.xMax - (lit ? 33 : 38), cy - 9, 18, 18), Symbol(5), ScaleMode.StretchToFill, true, 0, play ? color : MenuStyle.White(lit ? 1 : 0.6f), 0, 0);
                    MenuStyle.Text(new Rect(r.x + 59, surface.y, bw - 105, surface.height), MenuLabels[i].ToUpperInvariant(),
                        UIKit.Face.Display, play ? 26 : 17, play ? color : MenuStyle.Ink, 0.045f, TextAnchor.MiddleLeft);
                }
                if (MenuStyle.Click(r)) { row = i; Activate(Rows[i]); return; }
                y += r.height + (play ? 19f : 13f);
            }
        }

        static Rect Modal(float w, float h, float width, float height)
        {
            var r = new Rect((w - width) * 0.5f, (h - height) * 0.5f, width, height);
            MenuStyle.Panel(r);
            return r;
        }

        static string StageTitle(int i) { var n = Stages[i].name; int dot = n.IndexOf('·'); return dot >= 0 ? n.Substring(dot + 1).Trim() : n; }

        Texture2D stagePreview;
        int previewNumber;

        static readonly string[] ChapterTabs = { "CH 1", "CH 2", "CH 3", "CH 4", "CH 5" };

        // Chapter 3-5 abhi bane nahi, sirf locked / coming soon dikhte hain
        static bool ChapterPlayable(int c) => c < 2;

        static string ChapterName(int c) => c == 0 ? "THE SHATTERED ORBIT" : c == 1 ? "THE STATION" : "COMING SOON";

        void DrawChapterMap(float w, float h)
        {
            bool compact = w < 860;
            float width = Mathf.Min(w - (compact ? 36 : 88), compact ? 590 : 1112);
            float x = (w - width) / 2, y = (h - (compact ? 716 : 614)) / 2;
            float list = compact ? width : width * 0.412f;
            float pad = compact ? 12 : 22;
            MenuStyle.Text(new Rect(x, y, width - 112, 52), "CHAPTER SELECT", UIKit.Face.Display, compact ? 34 : 43, MenuStyle.Ink, -0.025f, TextAnchor.MiddleLeft);
            if (MenuStyle.Button(new Rect(x + width - 98, y + 4, 98, 44), "Back", size: 15)) { CloseOverlay(); return; }
            y += compact ? 65 : 82;

            // 5 tabs: chapters 3-5 are shown dimmed
            float gap = 6f, tab = (list - gap * 4f) / 5f;
            for (int i = 0; i < ChapterTabs.Length; i++)
            {
                var r = new Rect(x + i * (tab + gap), y, tab, 48);
                bool open = ChapterPlayable(i);
                bool sel = chapter == i;
                MenuStyle.Tile(r, primary: sel, lit: r.Contains(Event.current.mousePosition), muted: !open && !sel);
                MenuStyle.Text(r, ChapterTabs[i], UIKit.Face.Display, 13,
                    sel ? MenuStyle.Focus : open ? MenuStyle.Muted : MenuStyle.White(MenuStyle.W50), 0.03f);
                if (MenuStyle.Click(r)) { chapter = i; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
            }

            float rowsTop = y + (compact ? 90 : 110);
            MenuStyle.Text(new Rect(x + 2, y + (compact ? 57 : 69), list, 24), ChapterName(chapter),
                UIKit.Face.Heavy, 14, MenuStyle.Kicker, 0.12f, TextAnchor.MiddleLeft);

            if (chapter == 1)
            {
                DrawStationRooms(x, y, rowsTop, list, width, compact);
                return;
            }
            float rowH = compact ? 43 : 52;
            int unlocked = GameFlow.Unlocked;
            for (int i = 0; i < (chapter == 0 ? Stages.Length : 1); i++)
            {
                bool current = chapter == 0 && i == stage;
                bool locked = chapter != 0 || i >= unlocked;
                var r = new Rect(x, rowsTop + i * (rowH + (compact ? 6 : 9)), list, rowH);
                bool hover = r.Contains(Event.current.mousePosition);
                MenuStyle.Tile(r, primary: current, lit: hover, muted: locked && !current);
                if (current) MenuStyle.Shape(new Rect(x + 6, r.y + 10, 4, r.height - 20), MenuStyle.Focus, 2);
                var line = new Rect(r.x + 19, r.y, r.width - 36, r.height);
                MenuStyle.Text(line, chapter == 0 ? (i + 1).ToString("00") : "--",
                    UIKit.Face.Display, 15, current ? MenuStyle.Focus : MenuStyle.Muted, 0.02f, TextAnchor.MiddleLeft);
                string rowName = chapter == 0 ? StageTitle(i) : "Coming soon";
                MenuStyle.Text(new Rect(line.x + 36, line.y, line.width - (locked ? 100 : 58), line.height),
                    rowName, UIKit.Face.Heavy, 18, locked ? MenuStyle.Muted : MenuStyle.Ink, 0, TextAnchor.MiddleLeft);
                if (locked) MenuStyle.Text(line, "LOCKED", UIKit.Face.Heavy, 11, MenuStyle.Muted, 0.02f, TextAnchor.MiddleRight);
                else if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(new Rect(line.xMax - 18, line.center.y - 9, 18, 18), Symbol(5), ScaleMode.StretchToFill, true, 0, current ? MenuStyle.Focus : MenuStyle.White(0.45f), 0, 0);
                if (MenuStyle.Click(r) && chapter == 0 && !locked) { stage = i; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
            }

            bool picture = chapter == 0 && !compact;
            int number = stage + 1;
            if (picture && previewNumber != number)
            {
                previewNumber = number;
                stagePreview = Resources.Load<Texture2D>("StageViews/" + number);
            }
            float rx = compact ? x : x + list + 38, rw = x + width - rx;
            var card = new Rect(rx, compact ? rowsTop + (chapter == 0 ? 356 : 60) : y, rw,
                compact ? (chapter == 0 ? 204 : 210) : 528);
            MenuStyle.Panel(card);
            rx += pad;
            rw -= 2 * pad;
            float ty = card.y + pad;
            if (picture && stagePreview != null)
            {
                float ph = Mathf.Min(245, rw * 0.56f);
                var frame = new Rect(rx, ty, rw, ph);
                GUI.DrawTexture(frame, stagePreview, ScaleMode.ScaleAndCrop, true, 0, Color.white, 0, 12);
                MenuStyle.Outline(frame, MenuStyle.White(0.26f), 12);
                ty += ph + 20;
            }
            if (picture)
            {
                MenuStyle.Text(new Rect(rx, ty, rw, 19), $"STAGE  {stage + 1:00}  /  07",
                    UIKit.Face.Heavy, 14, MenuStyle.Kicker, 0.08f, TextAnchor.MiddleLeft);
                ty += 24;
            }
            else if (chapter > 1)
            {
                MenuStyle.Text(new Rect(rx, ty, rw, 19), "CHAPTER " + (chapter + 1) + "   ·   LOCKED",
                    UIKit.Face.Heavy, 14, MenuStyle.Kicker, 0.08f, TextAnchor.MiddleLeft);
                ty += 24;
            }
            string title = chapter == 0 ? StageTitle(stage).ToUpperInvariant() : "COMING SOON";
            MenuStyle.Text(new Rect(rx, ty, rw, 42), title, UIKit.Face.Display, compact ? 26 : 35, MenuStyle.Ink, -0.02f, TextAnchor.MiddleLeft);
            string hint = chapter == 0 ? Stages[stage].hint
                        : "This chapter is not ready yet. Check back in a future update.";
            UIKit.Label(new Rect(rx, ty + 47, rw, 58), hint, UIKit.Style(UIKit.Face.Body, 17, MenuStyle.Muted, TextAnchor.UpperLeft, true));
            float bottom = card.yMax - pad - 59;
            if (!CanStart)
            {
                string note = chapter == 0 ? $"Complete stage {stage} to unlock."
                            : "Coming soon";
                MenuStyle.Text(new Rect(rx, bottom - 28, rw, 20), note, UIKit.Face.Heavy, 15, MenuStyle.Amber, 0, TextAnchor.MiddleLeft);
            }
            string label = CanStart ? "Start" : chapter > 1 ? "Coming soon" : "Locked";
            if (MenuStyle.Button(new Rect(rx, bottom, rw, 53), label, primary: true, enabled: CanStart, size: 20)) StartGame();
        }

        void DrawStationRooms(float x, float y, float top, float list, float width, bool compact)
        {
            int unlocked = GameFlow.HasChapterTwo ? GameFlow.UnlockedRoom : 0;
            var rooms = GameFlow.StationRooms;
            float height = compact ? 46f : 56f;
            for (int i = 0; i < rooms.Length; i++)
            {
                bool locked = i >= unlocked;
                bool selected = !locked && room == i;
                var rowRect = new Rect(x, top + i * (height + 8), list, height);
                MenuStyle.Tile(rowRect, primary: selected, lit: !locked && rowRect.Contains(Event.current.mousePosition), muted: locked);
                if (selected) MenuStyle.Shape(new Rect(x + 6, rowRect.y + 10, 4, height - 20), MenuStyle.Focus, 2);
                var line = new Rect(x + 18, rowRect.y, list - 36, height);
                MenuStyle.Text(new Rect(line.x, line.y, 64, height), $"Room {i + 1}", UIKit.Face.Display, 16,
                    selected ? MenuStyle.Focus : MenuStyle.Muted, 0, TextAnchor.MiddleLeft);
                MenuStyle.Text(new Rect(line.x + 74, line.y, line.width - 139, height), rooms[i], UIKit.Face.Heavy, 16,
                    locked ? MenuStyle.Muted : MenuStyle.Ink, 0, TextAnchor.MiddleLeft);
                if (locked) MenuStyle.Text(line, "LOCKED", UIKit.Face.Heavy, 11, MenuStyle.Muted, 0.02f, TextAnchor.MiddleRight);
                if (!locked && MenuStyle.Click(rowRect)) { room = i; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
            }

            float right = compact ? x : x + list + 38;
            var card = new Rect(right, compact ? top + 332 : y + 118, x + width - right, compact ? 202 : 274);
            MenuStyle.Panel(card);
            float pad = compact ? 16 : 28;
            var content = new Rect(right + pad, card.y + pad, card.width - 2 * pad, 20);
            MenuStyle.Text(content, $"{unlocked} OF {rooms.Length} ROOMS UNLOCKED", UIKit.Face.Heavy, 14, MenuStyle.Kicker, 0.08f, TextAnchor.MiddleLeft);
            content.y += compact ? 29 : 44;
            content.height = 42;
            MenuStyle.Text(content, rooms[room].ToUpperInvariant(), UIKit.Face.Display, compact ? 25 : 32, MenuStyle.Ink, -0.02f, TextAnchor.MiddleLeft);
            content.y += 46;
            content.height = 22;
            MenuStyle.Text(content, CanStart ? "Start at the room entrance." : "Chapter 2 is unavailable in this build.",
                UIKit.Face.Body, 17, MenuStyle.Muted, 0, TextAnchor.MiddleLeft);
            var start = new Rect(content.x, card.yMax - pad - 56, content.width, 52);
            if (MenuStyle.Button(start, CanStart ? $"Start Room {room + 1}" : "Locked", primary: true, enabled: CanStart, size: 19)) StartGame();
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
            y = GuideText(x, y + 6f, inner, "Movement", "Move with WASD, look with the mouse and jump with Space. Press Esc to pause.");
            y = GuideText(x, y + 17f, inner, "Chapter 1   /   Gravity", "Press E near a marked zone to change which way objects fall.");
            y = GuideText(x, y + 17f, inner, "Chapter 1   /   Freeze", "Face a marked object and press Q to freeze it. Hold Q and move to steer it.");
            y = GuideText(x, y + 17f, inner, "Chapter 2   /   Blaster", "Right click to aim, left click to fire and R to reload. Press E for the shield or hold E at the generator.");
            GuideText(x, y + 17f, inner, "Touch", "Use the joystick to move, drag to look and tap the action buttons.");
            if (MenuStyle.Button(new Rect(x, r.yMax - 35f - 52f, 208f, 52f), "Back", true, primary: true, size: 21)) CloseOverlay();
        }

        static float GuideText(float x, float y, float width, string title, string text)
        {
            if (title != null)
            {
                MenuStyle.Text(new Rect(x, y, width, 22f), title, UIKit.Face.Heavy, 17, MenuStyle.Kicker, 0f, TextAnchor.MiddleLeft);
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
            MenuStyle.Text(new Rect(0, cy + 18f, w, 36f), (chapter == 1 ? $"ROOM {room + 1} · {GameFlow.StationRooms[room].ToUpperInvariant()}" : Stages[stage].name.ToUpperInvariant()), UIKit.Face.Display, 28, 1f, 0.12f, TextAnchor.UpperCenter);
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
            if (chapter == 1) GameFlow.StartChapterTwo(room + 1);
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
