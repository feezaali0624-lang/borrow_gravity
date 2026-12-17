using System;
using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Step-by-step control prompts ("Press W to walk forward"...). Each card stays on screen until the player does it,
    /// then ticks green and the next one slides in. Ends with a gravity bridge: E to drop it, cross, E to switch off.
    /// </summary>
    public class TutorialPrompts : MonoBehaviour
    {
        [Tooltip("Teach W/S/A/D and Space first (Level 1 only).")]
        public bool teachMovement = true;
        [Header("Gravity bridge lesson")]
        public GravityZone zone;
        [Tooltip("World x where the 'press E' card appears.")]
        public float promptX = 7f;
        [Tooltip("World x that counts as 'across the bridge'.")]
        public float crossedX = 18f;
        public bool teachGravityOff = true;
        [Tooltip("Optional: after gravity goes OFF, teach Q by freezing this (the bridge as it floats away).")]
        public Nullifiable freezeTarget;
        public string doneText = "Nice! E switches gravity on and off. You'll need it later.";
        public string kicker = "TRAINING";
        [Tooltip("What drops: shown in the cards (bridge, floor...).")]
        public string thing = "bridge";
        [Tooltip("Cards stay hidden until player A gets past this x (so a mid-level lesson doesn't show at the start).")]
        public float showFromX = -9999f;

        class Step
        {
            public string key, text;
            public Func<PlayerController, bool> done;
            public Func<PlayerController, bool> skip;
            /// <summary>If this stops being true the lesson steps back one card (e.g. gravity switched off again).</summary>
            public Func<bool> holds;
        }

        readonly List<Step> steps = new List<Step>();
        int index;
        float stepShownAt, doneAt = -1f, finishedAt = -1f;
        float heldTime;
        bool sawLeft, sawRight;
        static bool movementLearned; // once per session: replays only repeat the gravity lesson

        void Start() => Build();

        void Build()
        {
            steps.Clear();
            index = 0;
            if (teachMovement && !movementLearned)
            {
                Func<PlayerController, bool> pastEdge = p => p.transform.position.x >= promptX;
                steps.Add(new Step { key = "W", text = "Press W to walk forward", done = p => Held(p.RawMove.y > 0.5f), skip = pastEdge });
                steps.Add(new Step { key = "S", text = "Press S to walk back", done = p => Held(p.RawMove.y < -0.5f), skip = pastEdge });
                steps.Add(new Step
                {
                    key = "A  D", text = "Press A and D to walk left and right",
                    done = p => { if (p.RawMove.x < -0.5f) sawLeft = true; if (p.RawMove.x > 0.5f) sawRight = true; return sawLeft && sawRight; },
                    skip = pastEdge
                });
                steps.Add(new Step { key = "Space", text = "Press Space to jump", done = Jumped, skip = pastEdge });
                steps.Add(new Step { key = "Space x2", text = "Press Space twice to double jump", done = DoubleJumped, skip = pastEdge });
            }
            if (zone != null && freezeTarget != null && teachGravityOff)
            {
                // the whole E/Q lesson happens standing on the bridge, so you see what each key does to it
                float onBridge = promptX + 2.5f;
                steps.Add(new Step { key = "D", text = "Walk right to the broken edge", done = p => p.transform.position.x >= promptX });
                steps.Add(new Step { key = "E", text = $"Press E to turn gravity ON. The {thing} drops into place.", done = p => zone.Mode != GravityMode.Zero });
                steps.Add(new Step { key = "D", text = $"Walk onto the {thing}", done = p => p.transform.position.x >= onBridge && p.IsGrounded, holds = () => zone.Mode != GravityMode.Zero });
                steps.Add(new Step { key = "E", text = $"Press E to turn gravity OFF. The {thing} floats up with you!", done = p => zone.Mode == GravityMode.Zero });
                steps.Add(new Step { key = "Q", text = $"Press Q to freeze the {thing}. It stops in the air.", done = p => freezeTarget.IsActive });
                steps.Add(new Step { key = "Q", text = $"Press Q again to unfreeze it", done = p => !freezeTarget.IsActive });
                steps.Add(new Step { key = "E", text = $"Press E to turn gravity ON. The {thing} drops back down.", done = p => zone.Mode != GravityMode.Zero });
                steps.Add(new Step { key = "D", text = $"Walk across the {thing}", done = p => p.transform.position.x >= crossedX, holds = () => zone.Mode != GravityMode.Zero });
            }
            else if (zone != null)
            {
                steps.Add(new Step { key = "D", text = "Walk right to the broken edge", done = p => p.transform.position.x >= promptX });
                steps.Add(new Step { key = "E", text = $"Press E to turn gravity ON. The {thing} will drop.", done = p => zone.Mode != GravityMode.Zero });
                steps.Add(new Step { key = "D", text = $"Walk across the {thing}", done = p => p.transform.position.x >= crossedX, holds = () => zone.Mode != GravityMode.Zero });
                if (teachGravityOff)
                    steps.Add(new Step { key = "E", text = freezeTarget != null ? $"Press E to turn gravity OFF. The {thing} floats away!" : "Press E again to turn gravity OFF",
                        done = p => zone.Mode == GravityMode.Zero });
                if (teachGravityOff && freezeTarget != null)
                    steps.Add(new Step { key = "Q", text = $"Face the {thing} (A) and press Q to freeze it in place", done = p => freezeTarget.IsActive });
            }
            stepShownAt = Time.time;
        }

        bool Held(bool on)
        {
            heldTime = on ? heldTime + Time.deltaTime : Mathf.Max(0f, heldTime - Time.deltaTime);
            return heldTime > 0.25f;
        }

        float lastVy;
        bool DoubleJumped(PlayerController p)
        {
            var rb = p.GetComponent<Rigidbody>();
            if (rb == null) return false;
            float vy = Vector3.Dot(rb.linearVelocity, p.Up);
            // a second jump in the air: upward speed kicks up while already airborne
            bool kick = !p.IsGrounded && vy - lastVy > 2f; // gravity only ever slows the rise, so any jump in speed is a jump
            lastVy = vy;
            return kick && airTime > 0.08f;
        }
        float airTime;

        static bool Jumped(PlayerController p)
        {
            var rb = p.GetComponent<Rigidbody>();
            return !p.IsGrounded && rb != null && Vector3.Dot(rb.linearVelocity, p.Up) > 2f;
        }

        bool Reached(PlayerController p)
        {
            if (!reached && p.transform.position.x >= showFromX) { reached = true; stepShownAt = Time.time; }
            return reached;
        }
        bool reached;

        static bool Active
        {
            get
            {
                var sm = StageManager.Instance;
                return sm != null && sm.State == StageState.Playing && !sm.MissionShowing;
            }
        }

        void Update()
        {
            if (!Active || index >= steps.Count) return;
            var p = Players.Get(0);
            if (p == null || !Reached(p)) return;
            var s = steps[index];
            airTime = p.IsGrounded ? 0f : airTime + Time.deltaTime;

            if (doneAt < 0f && s.holds != null && !s.holds() && index > 0)
            {
                index--; heldTime = 0f; stepShownAt = Time.time;
                return;
            }
            if (doneAt < 0f)
            {
                bool skipped = s.skip != null && s.skip(p);
                if (skipped || (Time.time - stepShownAt > 0.35f && s.done(p)))
                {
                    if (skipped) { Next(); return; }
                    doneAt = Time.time;
                    Sfx.Play(SfxId.Tick, 0.7f, 1.25f);
                }
            }
            else if (Time.time - doneAt > 0.7f) Next();
        }

        void Next()
        {
            index++;
            doneAt = -1f;
            heldTime = 0f;
            stepShownAt = Time.time;
            if (teachMovement && index >= 5) movementLearned = true;
            if (index >= steps.Count)
            {
                finishedAt = Time.time;
                Sfx.Play(SfxId.Success, 0.6f);
            }
        }

        string KeyLabel(string key)
        {
            if (!ControlWords.Touch) return key;
            switch (key)
            {
                case "E": return "GRAVITY";
                case "Space": return "JUMP";
                case "Space x2": return "JUMP x2";
                case "Q": return "FREEZE";
                default: return "STICK";
            }
        }

        string Line(string text)
        {
            if (!ControlWords.Touch) return text;
            text = text.Replace("Press W to walk forward", "Push the stick up to walk forward")
                       .Replace("Press S to walk back", "Pull the stick down to walk back")
                       .Replace("Press A and D to walk left and right", "Push the stick left and right")
                       .Replace("(A) ", "");
            return ControlWords.Board(text);
        }

        public static bool Showing { get; private set; }
        void OnDisable() => Showing = false;

        void OnGUI()
        {
            Showing = false;
            if (!Active) return;
            var p0 = Players.Get(0);
            if (p0 == null || !Reached(p0)) return;
            bool finished = index >= steps.Count;
            if (finished && (finishedAt < 0f || Time.time - finishedAt > 3.2f)) return;

            Showing = true;
            UIKit.Begin();
            float w = UIKit.Width, h = UIKit.Height;
            float slide = Mathf.Clamp01((Time.time - (finished ? finishedAt : stepShownAt)) / 0.25f);
            float alpha = slide;
            if (finished) alpha *= Mathf.Clamp01((3.2f - (Time.time - finishedAt)) / 0.4f);

            float width = Mathf.Min(w - 36f, 540f);
            var r = new Rect((w - width) * 0.5f, h * 0.71f + (1f - slide) * 14f, width, 74f);
            MenuStyle.Glass(r, 10f, 0.94f * alpha);

            if (finished)
            {
                UIKit.Text(r, doneText, UIKit.Style(UIKit.Face.Heavy, 17, MenuStyle.White(alpha), TextAnchor.MiddleCenter, true));
                return;
            }

            var s = steps[index];
            bool ticked = doneAt >= 0f;

            // key cap
            string label = KeyLabel(s.key);
            float capW = Mathf.Max(52f, MenuStyle.Measure(label, UIKit.Face.Heavy, 18, 0f) + 26f);
            var cap = new Rect(r.x + 16f, r.center.y - 23f, capW, 46f);
            float pulse = ticked ? 1f : 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 3f));
            Color accent = ticked ? UIKit.Good : MenuStyle.Teal;
            UIKit.Fill(cap, new Color(accent.r, accent.g, accent.b, 0.18f * alpha));
            UIKit.Frame(cap, new Color(accent.r, accent.g, accent.b, pulse * alpha), 2f);
            UIKit.Text(cap, ticked ? "OK" : label, UIKit.Style(UIKit.Face.Heavy, 18, MenuStyle.White(alpha), TextAnchor.MiddleCenter));

            // step counter + instruction
            float tx = cap.xMax + 16f;
            var kickRect = new Rect(tx, r.y + 10f, r.xMax - tx - 14f, 16f);
            var kc = MenuStyle.Kicker; kc.a = 0.85f * alpha;
            UIKit.Text(kickRect, $"{kicker}  {index + 1}/{steps.Count}", UIKit.Style(UIKit.Face.Heavy, 11, kc, TextAnchor.MiddleLeft));
            var body = new Rect(tx, r.y + 26f, r.xMax - tx - 14f, r.height - 32f);
            UIKit.Text(body, Line(s.text), UIKit.Style(UIKit.Face.Heavy, 17, MenuStyle.White(alpha), TextAnchor.MiddleLeft, true));
        }
    }
}
