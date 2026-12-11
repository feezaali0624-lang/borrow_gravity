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
            ("1 · Shattered Orbit", "Learn to bend gravity and freeze objects.", 1),
            ("2 · Upside-Down Station", "Flip the station, find the engine.", 2),
            ("3 · Collapsing Return", "Carry the engine home — fast.", 3),
            ("4 · Event Horizon", "Cross the eclipse before the light goes out.", 4),
            ("5 · Final Repair", "Combine both powers to repair the ship.", 5),
            ("6 · Ship Graveyard", "Ride the salvage cranes past the dead fleet.", 6),
            ("7 · The Warden", "Find the 10 engine parts. It will hunt you.", 7),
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

        const float SplashSeconds = 3.2f;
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
            if (t >= SplashSeconds || skip) { splashDone = true; introFade = 1f; return false; }
            return true;
        }

        void DrawSplash(float w, float h)
        {
            float t = Time.unscaledTime - splashStart;
            float a = Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01((SplashSeconds - t) / 0.6f);
            UIKit.Fill(new Rect(0, 0, w, h), new Color(0.03f, 0.08f, 0.14f));
            int size = Mathf.RoundToInt(Mathf.Min(w * 0.12f, 96f));
            float y = h * 0.5f - size;
            MenuStyle.Text(new Rect(0, y, w, size), "BORROW", UIKit.Face.Display, size, a);
            MenuStyle.Text(new Rect(0, y + size * 0.86f, w, size), "GRAVITY", UIKit.Face.Display, size, a);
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
                    if (PlayerKeys.Pressed(Key.W) || PlayerKeys.Pressed(Key.UpArrow)) ChangeStage(-2);
                    if (PlayerKeys.Pressed(Key.S) || PlayerKeys.Pressed(Key.DownArrow)) ChangeStage(2);
                    if (Confirm() && CanStart) StartGame();
                }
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

        bool CanStart => chapter == 0 && stage < GameFlow.Unlocked;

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
            if (!menuLive) UIKit.Fill(screen, new Color(0.02f, 0.06f, 0.12f, 0.58f));
            if (overlay == Overlay.ChapterMap) DrawChapterMap(w, h);
            else if (overlay == Overlay.Controls) DrawControls(w, h);
            else if (overlay == Overlay.Credits) DrawCredits(w, h);
            else if (overlay == Overlay.Quit) DrawQuit(w, h);
            else if (overlay == Overlay.Launch) DrawLaunch(w, h);
            else if (overlay == Overlay.Settings) { if (SettingsPanel.Draw(w, h)) CloseOverlay(); }
            if (introFade > 0f) UIKit.Fill(screen, new Color(0, 0, 0, introFade));
        }

        static readonly string[] MenuLabels = { "Play", "How to Play", "Options", "Credits", "Quit" };

        void DrawTitle(float w, float h, bool live)
        {
            float width = Mathf.Min(w * 0.83f, 360f);
            float x = Mathf.Clamp(w * 0.075f, 18f, 118f), top = (h - 565f) * 0.5f;
            int size = Mathf.RoundToInt(Mathf.Min(86f, width * 0.24f));
            MenuStyle.Text(new Rect(x, top, width, size), "BORROW", UIKit.Face.Display, size, 1f);
            MenuStyle.Text(new Rect(x, top + size * 0.86f, width, size), "GRAVITY", UIKit.Face.Display, size, 1f);
            float y = top + size * 1.86f + 44f;
            for (int i = 0; i < Rows.Length; i++)
            {
                float buttonWidth = Mathf.Min(width, i == 0 ? 250f : 222f);
                var button = new Rect(x + (width - buttonWidth) * 0.5f, y, buttonWidth, i == 0 ? 66f : 54f);
                if (live && button.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseMove) row = i;
                if (MenuStyle.Button(button, MenuLabels[i], live && row == i, i % 4, primary: i == 0, enabled: live, size: i == 0 ? 23 : 17))
                {
                    row = i;
                    Activate(Rows[i]);
                }
                y += i == 0 ? 84f : 64f;
            }
        }

        static Rect Modal(float w, float h, float width, float height)
        {
            var r = new Rect((w - width) * 0.5f, (h - height) * 0.5f, width, height);
            MenuStyle.Panel(r);
            return r;
        }

        void DrawChapterMap(float w, float h)
        {
            bool narrow = w < 590f;
            int columns = narrow ? 1 : 2;
            var r = Modal(w, h, Mathf.Min(w * 0.94f, 760f), narrow ? 665f : 535f);
            float x = r.x + 24f, inner = r.width - 48f;
            MenuStyle.Text(new Rect(x, r.y + 22f, inner, 42f), "CHAPTER MAP", UIKit.Face.Display, 31, 1f, align: TextAnchor.MiddleLeft);
            float tabWidth = (inner - 10f) * 0.5f;
            if (MenuStyle.Button(new Rect(x, r.y + 78f, tabWidth, 46f), "Chapter 1", primary: chapter == 0)) chapter = 0;
            if (MenuStyle.Button(new Rect(x + tabWidth + 10f, r.y + 78f, tabWidth, 46f), "Chapter 2", cut: 1, primary: chapter == 1)) chapter = 1;
            MenuStyle.Text(new Rect(x, r.y + 134f, inner, 19f), chapter == 0 ? "THE SHATTERED ORBIT" : "THE STATION",
                UIKit.Face.Heavy, 12, 1f, 0.12f, TextAnchor.MiddleLeft);
            var summary = new Rect(x + 52f, r.y + 166f, inner - 104f, 60f);
            if (chapter == 0)
            {
                if (MenuStyle.Button(new Rect(x, summary.y + 4f, 44f, 48f), "‹", cut: 3, size: 23)) ChangeStage(-1);
                if (MenuStyle.Button(new Rect(r.xMax - 68f, summary.y + 4f, 44f, 48f), "›", cut: 1, size: 23)) ChangeStage(1);
                MenuStyle.Text(new Rect(summary.x, summary.y, summary.width, 25f), Stages[stage].name.ToUpperInvariant(),
                    UIKit.Face.Display, narrow ? 16 : 21, 1f);
                MenuStyle.Paragraph(new Rect(summary.x, summary.y + 26f, summary.width, 33f), Stages[stage].hint, UIKit.Face.Body, 14, 0.9f);

                float gap = 8f, routeWidth = (inner - gap * (columns - 1)) / columns;
                for (int i = 0; i < Stages.Length; i++)
                {
                    bool unlocked = i < GameFlow.Unlocked;
                    var tile = new Rect(x + (i % columns) * (routeWidth + gap), r.y + 237f + i / columns * 49f, routeWidth, 43f);
                    MenuStyle.Tile(tile, i % 4, primary: stage == i && unlocked, lit: stage == i, muted: !unlocked);
                    var label = new Rect(tile.x + 20f, tile.y, tile.width - 40f, tile.height - 4f);
                    MenuStyle.Text(label, Stages[i].name.ToUpperInvariant(), UIKit.Face.Heavy, 14, unlocked ? 1f : 0.74f, align: TextAnchor.MiddleLeft);
                    MenuStyle.Text(label, unlocked ? "" : "LOCKED", UIKit.Face.Heavy, 10, 0.78f, align: TextAnchor.MiddleRight);
                    if (MenuStyle.Click(tile)) { stage = i; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
                }
            }
            else
            {
                MenuStyle.Text(summary, "2 · THE STATION", UIKit.Face.Display, 22, 1f);
                var chapterStage = new Rect(x, r.y + 237f, inner, 46f);
                MenuStyle.Button(chapterStage, "The Station · Locked", cut: 2, enabled: false);
            }
            if (!CanStart)
                MenuStyle.Text(new Rect(x, r.yMax - 90f, inner, 21f), chapter == 0 ? "Complete the preceding stage to unlock this one." : "Chapter 2 is unavailable in this build.",
                    UIKit.Face.Body, 14, 0.9f);

            if (MenuStyle.Button(new Rect(x, r.yMax - 66f, 118f, 45f), "Back", cut: 3)) CloseOverlay();
            if (MenuStyle.Button(new Rect(r.xMax - 142f, r.yMax - 66f, 118f, 45f), "Start", primary: true, enabled: CanStart)) StartGame();
        }

        void DrawCredits(float w, float h)
        {
            var r = Modal(w, h, Mathf.Min(w * 0.92f, 440f), 240f);
            MenuStyle.Text(new Rect(r.x + 26f, r.y + 22f, r.width - 52f, 42f), "CREDITS", UIKit.Face.Display, 33, 1f);
            MenuStyle.Paragraph(new Rect(r.x + 26f, r.y + 86f, r.width - 52f, 65f), "Borrow Gravity\nGames by Genius", UIKit.Face.Body, 19, 1f);
            if (MenuStyle.Button(new Rect(r.center.x - 66f, r.yMax - 66f, 132f, 46f), "Back", true, primary: true)) CloseOverlay();
        }

        void DrawControls(float w, float h)
        {
            var r = Modal(w, h, Mathf.Min(w * 0.92f, 640f), 466f);
            float x = r.x + 28f, inner = r.width - 56f;
            MenuStyle.Text(new Rect(x, r.y + 20f, inner, 45f), "HOW TO PLAY", UIKit.Face.Display, 33, 1f, align: TextAnchor.MiddleLeft);
            MenuStyle.Paragraph(new Rect(x, r.y + 76f, inner, 48f),
                "You control one astronaut with both powers. Cross floating platforms and use checkpoints along the route.", UIKit.Face.Body, 16, 1f, TextAnchor.UpperLeft);
            DrawGuideTip(x, r.y + 130f, inner, "CHANGE GRAVITY", "Near a marked zone, use Gravity to cycle its available directions and open a route.");
            DrawGuideTip(x, r.y + 194f, inner, "FREEZE AND STEER", "Face a marked object and tap Freeze to stop it falling. Hold the power and move to steer it.");
            DrawGuideTip(x, r.y + 258f, inner, "KEYBOARD", "Move with WASD or the arrow keys. Space jumps, E changes gravity, and Q freezes objects. Hold Q and move to steer.");
            DrawGuideTip(x, r.y + 322f, inner, "TOUCH", "Move with the joystick or arrows, then tap Jump, Gravity or Freeze. Hold Freeze and move to steer.");
            if (MenuStyle.Button(new Rect(x, r.yMax - 65f, 120f, 44f), "Back", true, primary: true)) CloseOverlay();
        }

        static void DrawGuideTip(float x, float y, float width, string title, string text)
        {
            MenuStyle.Text(new Rect(x, y, width, 18f), title, UIKit.Face.Display, 14, 1f, 0.04f, TextAnchor.MiddleLeft);
            MenuStyle.Paragraph(new Rect(x, y + 22f, width, 42f), text, UIKit.Face.Body, 14, 0.92f, TextAnchor.UpperLeft);
        }

        void DrawQuit(float w, float h)
        {
            var r = Modal(w, h, Mathf.Min(w * 0.92f, 600f), 170f);
            float x = r.x + 26f, inner = r.width - 52f;
            MenuStyle.Text(new Rect(x, r.y + 26f, inner, 22f), "QUIT GAME?", UIKit.Face.Display, 29, 1f, 0.02f, TextAnchor.UpperLeft);
            MenuStyle.Text(new Rect(x, r.y + 26f + 22f + 16f, inner, 18f), "End the current game session?", UIKit.Face.Body, 14, MenuStyle.W50, 0f, TextAnchor.UpperLeft);
            var quit = new Rect(r.xMax - 26f - 96f, r.yMax - 26f - 34f, 96f, 34f);
            var stay = new Rect(quit.x - 10f - 96f, quit.y, 96f, 34f);
            if (MenuStyle.Button(stay, "Stay", !quitSelected, 3)) CloseOverlay();
            if (MenuStyle.Button(quit, "Quit", quitSelected, primary: true)) Quit();
        }

        void DrawLaunch(float w, float h)
        {
            float cy = h * 0.5f - 50f;
            MenuStyle.Text(new Rect(0, cy, w, 12f), "LAUNCHING", UIKit.Face.Heavy, 10, MenuStyle.W50, 0.3f, TextAnchor.UpperCenter);
            MenuStyle.Text(new Rect(0, cy + 18f, w, 36f), Stages[stage].name.ToUpperInvariant(), UIKit.Face.Display, 28, 1f, 0.12f, TextAnchor.UpperCenter);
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
            if (stage == 0 && cutscene) GameFlow.StartNewGame();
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
