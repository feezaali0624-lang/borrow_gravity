using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Shared styling for the glass buttons, frosted panels and status cards.
    /// </summary>
    public static class MenuStyle
    {
        public const float W80 = 0.8f, W50 = 0.5f, W25 = 0.25f, W12 = 0.12f;

        /// <summary>Strength of the soft text shadow (raise it where text sits over the busy game view).</summary>
        public static float ShadowAlpha = 0.35f;

        static readonly Dictionary<long, float> charWidths = new Dictionary<long, float>();

        public static Color White(float a = 1f) => new Color(1f, 1f, 1f, a);

        /// <summary>Rectangle outline (radius 0) or rounded outline / pill (radius &gt; 0). stroke 0 = filled.</summary>
        public static void Box(Rect r, float alpha, float stroke = 1f, float radius = 0f)
        {
            if (alpha <= 0f || Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, White(alpha), stroke, radius);
        }

        public static readonly Color Teal = new Color(0.32f, 0.79f, 0.83f);   // --cyan #51c7d3
        public static readonly Color Amber = Hex(0xffbf69);
        public static readonly Color Ink = Hex(0xf5f8f6), Muted = Hex(0xbdcfdb), Kicker = Hex(0x93edff), Focus = Hex(0x8df2fa);
        static Texture2D orbital, panelTex;

        static Color Hex(int rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        public static bool HasOrbitalArt => OrbitalArt != null;
        static Texture2D OrbitalArt => orbital != null ? orbital : orbital = Resources.Load<Texture2D>("UIOrbital");

        /// <summary>The menu backdrop: the orbital art (cover, anchored 68% across) under the design's two dark gradients.</summary>
        public static void OrbitBackdrop(Rect rect)
        {
            if (Event.current.type != EventType.Repaint || !HasOrbitalArt) return;
            float imageAspect = (float)orbital.width / orbital.height;
            float viewAspect = rect.width / rect.height;
            float u = Mathf.Min(1f, viewAspect / imageAspect), v = Mathf.Min(1f, imageAspect / viewAspect);
            GUI.DrawTextureWithTexCoords(rect, orbital, new Rect((1f - u) * 0.68f, (1f - v) * 0.5f, u, v));
            // linear-gradient(90deg, #050e218c, #081b2e48 30%, transparent 56%), linear-gradient(0deg, #07101d72, transparent 29%)
            if (shadeH == null) shadeH = Gradient(256, 1, x => x < 0.3f ? Color.Lerp(Hex(0x050e21, 0.55f), Hex(0x081b2e, 0.28f), x / 0.3f)
                                                         : x < 0.56f ? Color.Lerp(Hex(0x081b2e, 0.28f), Hex(0x081b2e, 0f), (x - 0.3f) / 0.26f) : Hex(0x081b2e, 0f));
            if (shadeV == null) shadeV = Gradient(1, 256, y => y > 0.71f ? Color.Lerp(Hex(0x07101d, 0f), Hex(0x07101d, 0.45f), (y - 0.71f) / 0.29f) : Hex(0x07101d, 0f));
            GUI.DrawTexture(rect, shadeH);
            GUI.DrawTexture(rect, shadeV);
        }
        static Texture2D shadeH, shadeV;

        static RenderTexture blurred;
        /// <summary>The orbital art, heavily blurred (dialog backdrop-filter: blur).</summary>
        public static void BlurredBackdrop(Rect rect)
        {
            if (Event.current.type != EventType.Repaint || !HasOrbitalArt) return;
            if (blurred == null)
            {
                var mid = RenderTexture.GetTemporary(96, 54, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                blurred = new RenderTexture(64, 36, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                var keepActive = RenderTexture.active;
                Graphics.Blit(orbital, mid);
                Graphics.Blit(mid, blurred);
                RenderTexture.active = keepActive;
                RenderTexture.ReleaseTemporary(mid);
            }
            float imageAspect = (float)orbital.width / orbital.height, viewAspect = rect.width / rect.height;
            float u = Mathf.Min(1f, viewAspect / imageAspect), v = Mathf.Min(1f, imageAspect / viewAspect);
            GUI.DrawTextureWithTexCoords(rect, blurred, new Rect((1f - u) * 0.68f, (1f - v) * 0.5f, u, v));
        }

        /// <summary>Dims everything behind a dialog (the design's ::backdrop #05101d9c).</summary>
        public static void Backdrop(Rect screen) => UIKit.Fill(screen, Hex(0x05101d, 0.61f));

        /// <summary>Dialog card: 150deg gradient #213d55 -> #0d2032, a solid 5 px ledge (#071425) and a soft drop shadow.</summary>
        public static void Panel(Rect rect, bool pause = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            Shape(new Rect(rect.x, rect.y + 6f, rect.width, rect.height), Hex(0x070c1e, 0.48f), 20f);
            if (panelTex == null)
                panelTex = Gradient2D(128, 128, 145f, t => Color.Lerp(Hex(0x253255, 0.98f), Hex(0x12142c, 0.98f), t));
            GUI.DrawTexture(rect, panelTex, ScaleMode.StretchToFill, true, 0f, Color.white, 0f, 20f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Hex(0xa8eaf2, 0.48f), 1.4f, 20f);
        }

        // Fixed-size ramps are shared across resolutions, including during a WebGL resize.
        static Texture2D action, normal, active;

        public static void Tile(Rect rect, int cut = 0, bool primary = false, bool lit = false, bool muted = false, bool bright = false, int shapeOverride = -1)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (normal == null)
            {
                normal = Gradient2D(64, 64, 155f, t => Color.Lerp(Hex(0x37446b, 0.86f), Hex(0x171d39, 0.91f), t));
                active = Gradient2D(64, 64, 155f, t => Color.Lerp(Hex(0x21647e), Hex(0x243554), t));
            }
            float radius = Mathf.Min(14f, rect.height * 0.26f);
            var surface = primary || bright || lit ? active : normal;
            if (muted && !lit) Shape(rect, Hex(0x0b1028, 0.62f), radius);
            else GUI.DrawTexture(rect, surface, ScaleMode.StretchToFill, true, 0, Color.white, 0, radius);
            var stroke = primary || lit || bright ? Focus : Hex(0xaabce9, muted ? 0.16f : 0.38f);
            Outline(rect, stroke, radius, primary || lit ? 1.7f : 1f);
        }

        public static void Outline(Rect r, Color color, float radius, float thickness = 1f)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, thickness, radius);
        }

        public static void ActionSurface(Rect rect, bool lit)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (action == null)
                action = Gradient2D(64, 64, 168f, t => Color.Lerp(Hex(0xffdb80), Hex(0xff903c), t));
            float radius = Mathf.Min(16f, rect.height * 0.26f);
            Shape(new Rect(rect.x, rect.y + 4f, rect.width, rect.height), Hex(0xbc5028), radius);
            GUI.DrawTexture(rect, action, ScaleMode.StretchToFill, true, 0, Color.white, 0, radius);
            if (lit) Shape(rect, White(0.18f), radius);
            Outline(rect, Hex(0xffebae, 0.9f), radius, 1.5f);
        }

        public static readonly Color ActionInk = Hex(0x2b1631);

        static Texture2D Gradient(int w, int h, System.Func<float, Color> f)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, h - 1 - y, w > 1 ? f((x + 0.5f) / w) : f((y + 0.5f) / h));
            tex.Apply();
            return tex;
        }

        static Texture2D Gradient2D(int w, int h, float cssAngle, System.Func<float, Color> f)
        {
            float dx = Mathf.Sin(cssAngle * Mathf.Deg2Rad), dy = -Mathf.Cos(cssAngle * Mathf.Deg2Rad);
            float len = Mathf.Abs(dx) + Mathf.Abs(dy);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w - 0.5f, v = (y + 0.5f) / h - 0.5f;
                tex.SetPixel(x, h - 1 - y, f((u * dx + v * dy) / len + 0.5f));
            }
            tex.Apply();
            return tex;
        }

        public static void Badge(Rect r) => Tile(r, bright: true);

        /// <summary>Dialog heading: heavy uppercase, tight tracking, 3 px hard shadow.</summary>
        public static void DialogTitle(Rect r, string text, int size, TextAnchor align = TextAnchor.MiddleCenter)
        {
            float keep = ShadowAlpha;
            ShadowAlpha = 0f;
            Text(new Rect(r.x, r.y + 3f, r.width, r.height), text, UIKit.Face.Display, size, new Color(0.03f, 0.09f, 0.15f), -0.035f, align);
            Text(r, text, UIKit.Face.Display, size, Ink, -0.035f, align);
            ShadowAlpha = keep;
        }

        /// <summary>The focus ring: 2 px #8df2fa outline, 4 px outside the element.</summary>
        public static void FocusRing(Rect r)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(new Rect(r.x - 5f, r.y - 5f, r.width + 10f, r.height + 10f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Focus, 2f, Mathf.Min(18f, r.height * 0.3f));
        }

        static Texture2D glassGradient;

        public static void Glass(Rect r, float radius = 12f, float alpha = 1f)
        {
            if (Event.current.type != EventType.Repaint || alpha <= 0f) return;
            if (glassGradient == null)
                glassGradient = Gradient2D(64, 64, 135f, t => Color.Lerp(Hex(0x202c4b, 0.94f), Hex(0x0e1128, 0.91f), t));
            Shape(new Rect(r.x, r.y + 3f, r.width, r.height), Hex(0x050b1b, 0.28f * alpha), radius);
            GUI.DrawTexture(r, glassGradient, ScaleMode.StretchToFill, true, 0f, White(alpha), 0f, radius);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Hex(0xb0eafa, 0.33f * alpha), 1.1f, radius);
        }

        public static void Progress(Rect rect, float fraction, Color? fill = null)
        {
            Shape(rect, White(0.15f), rect.height * 0.5f);
            rect.width *= Mathf.Clamp01(fraction);
            if (rect.width > 0f) Shape(rect, fill ?? Hex(0x62e1ec), Mathf.Min(rect.height, rect.width) * 0.5f);
        }

        public static void Line(float x, float y, float w, float alpha, float h = 1f) => UIKit.Fill(new Rect(x, y, w, h), White(alpha));

        public static void DashedLine(float x0, float x1, float y, float alpha)
        {
            for (float x = x0; x < x1; x += 7f) Line(x, y, Mathf.Min(4f, x1 - x), alpha);
        }

        /// <summary>Corner brackets top-left and bottom-right, like the active row in the design.</summary>
        public static void Brackets(Rect r, float len = 12f, float t = 2f, float alpha = 1f)
        {
            var c = White(alpha);
            UIKit.Fill(new Rect(r.x - 2f, r.y - 2f, len, t), c);
            UIKit.Fill(new Rect(r.x - 2f, r.y - 2f, t, len), c);
            UIKit.Fill(new Rect(r.xMax + 2f - len, r.yMax + 2f - t, len, t), c);
            UIKit.Fill(new Rect(r.xMax + 2f - t, r.yMax + 2f - len, t, len), c);
        }

        static Color tint = Color.white;
        static GUIStyle Font(UIKit.Face face, int size, float alpha) =>
            UIKit.Style(face, size, new Color(tint.r, tint.g, tint.b, tint.a * alpha), TextAnchor.UpperLeft);

        /// <summary>Text in a given colour (kickers #9ce4ea, body #bdcfdb ...), otherwise like <see cref="Text"/>.</summary>
        public static void Text(Rect r, string text, UIKit.Face face, int size, Color color, float spacingEm = 0f,
            TextAnchor align = TextAnchor.MiddleCenter, float yOffset = 0f)
        {
            var keep = tint;
            tint = color;
            Text(r, text, face, size, 1f, spacingEm, align, yOffset);
            tint = keep;
        }

        /// <summary>Width of text with extra letter spacing (em = fraction of the font size).</summary>
        public static float Measure(string text, UIKit.Face face, int size, float spacingEm)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var st = Font(face, size, 1f);
            if (spacingEm == 0f) return st.CalcSize(new GUIContent(text)).x;
            float w = 0f, gap = spacingEm * size;
            foreach (char ch in text)
            {
                long key = ((long)face << 40) | ((long)size << 24) | ch;
                if (!charWidths.TryGetValue(key, out float cw))
                {
                    cw = ch == ' ' ? st.CalcSize(new GUIContent("a a")).x - st.CalcSize(new GUIContent("aa")).x : st.CalcSize(new GUIContent(ch.ToString())).x;
                    charWidths[key] = cw;
                }
                w += cw + gap;
            }
            return w - gap;
        }

        /// <summary>Letter-spaced text inside r, aligned left / centre / right and vertically centred.</summary>
        public static void Text(Rect r, string text, UIKit.Face face, int size, float alpha, float spacingEm = 0f,
            TextAnchor align = TextAnchor.MiddleCenter, float yOffset = 0f)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text) || alpha <= 0f) return;
            float total = Measure(text, face, size, spacingEm);
            if (r.width > 0f && total > r.width && size > 10)
            {
                size = Mathf.Max(10, Mathf.FloorToInt(size * r.width / total));
                total = Measure(text, face, size, spacingEm);
            }
            float x = align == TextAnchor.MiddleLeft || align == TextAnchor.UpperLeft ? r.x
                    : align == TextAnchor.MiddleRight || align == TextAnchor.UpperRight ? r.xMax - total
                    : r.center.x - total * 0.5f;
            float lineH = size * 1.35f;
            float y = (align == TextAnchor.UpperLeft || align == TextAnchor.UpperCenter || align == TextAnchor.UpperRight ? r.y : r.center.y - lineH * 0.5f) + yOffset;
            var st = Font(face, size, alpha);
            var shadow = UIKit.Style(face, size, new Color(0f, 0f, 0f, ShadowAlpha * alpha), TextAnchor.UpperLeft);
            if (spacingEm == 0f)
            {
                if (ShadowAlpha > 0f) UIKit.Label(new Rect(x + 1f, y + 1.5f, total + 4f, lineH), text, shadow);
                UIKit.Label(new Rect(x, y, total + 4f, lineH), text, st);
                return;
            }
            float gap = spacingEm * size;
            foreach (char ch in text)
            {
                long key = ((long)face << 40) | ((long)size << 24) | ch;
                charWidths.TryGetValue(key, out float cw);
                string s = ch.ToString();
                if (ShadowAlpha > 0f) UIKit.Label(new Rect(x + 1f, y + 1.5f, cw + 4f, lineH), s, shadow);
                UIKit.Label(new Rect(x, y, cw + 4f, lineH), s, st);
                x += cw + gap;
            }
        }

        /// <summary>Wrapped paragraph text (no letter spacing).</summary>
        public static void Paragraph(Rect r, string text, UIKit.Face face, int size, float alpha, TextAnchor align = TextAnchor.UpperCenter)
        {
            var st = UIKit.Style(face, size, White(alpha), align, true);
            UIKit.Label(r, text, st);
        }

        public static void Shape(Rect r, Color c, float radius = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);
        }

        /// <summary>
        /// The little astronaut mascot (white suit, dark visor, cyan details) waving a glowing light-stick.
        /// feet = bottom-centre point in reference pixels; about 250 px tall at scale 1.
        /// </summary>
        public static void Astronaut(Vector2 feet, float scale)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color white = new Color(0.95f, 0.95f, 0.96f), shade = new Color(0.82f, 0.83f, 0.86f), grey = new Color(0.36f, 0.37f, 0.4f);
            Color visor = new Color(0.1f, 0.1f, 0.12f), cyan = new Color(0.36f, 0.88f, 1f);
            Rect R(float x, float y, float w, float h) => new Rect(feet.x + x * scale, feet.y + y * scale, w * scale, h * scale);
            float t = Time.unscaledTime;

            // legs with cyan stripes
            Shape(R(-38, -64, 34, 64), white, 6f * scale);
            Shape(R(4, -64, 34, 64), shade, 6f * scale);
            Shape(R(-38, -14, 34, 5), cyan);
            Shape(R(4, -14, 34, 5), cyan);
            // backpack, body (lit left, shaded right), shoulder band, chest panel
            Shape(R(30, -178, 44, 96), grey, 10f * scale);
            Shape(R(-58, -156, 116, 100), white, 18f * scale);
            Shape(R(2, -156, 56, 100), shade, 18f * scale);
            Shape(R(-40, -152, 80, 9), new Color(0.72f, 0.73f, 0.76f), 4f * scale);
            Shape(R(-24, -116, 48, 24), visor, 6f * scale);
            Shape(R(-17, -108, 9, 9), cyan, 4.5f * scale);
            Shape(R(-4, -107, 20, 3), white);
            Shape(R(-4, -101, 14, 3), white);
            // right arm + glove
            Shape(R(50, -142, 20, 46), shade, 9f * scale);
            Shape(R(54, -104, 18, 18), cyan, 4f * scale);
            // helmet with visor and a glint
            Shape(R(-62, -270, 124, 124), white, 62f * scale);
            Shape(R(2, -268, 58, 118), new Color(shade.r, shade.g, shade.b, 0.55f), 50f * scale);
            Shape(R(-44, -238, 88, 54), visor, 24f * scale);
            Shape(R(-30, -230, 22, 8), new Color(1f, 1f, 1f, 0.18f), 4f * scale);

            // left arm raised with the light-stick, waving around the shoulder
            var keep = GUI.matrix;
            float wave = Mathf.Sin(t * 2.6f) * 9f;
            GUIUtility.RotateAroundPivot(wave, new Vector2(feet.x - 52f * scale, feet.y - 140f * scale) * UIKit.Scale);
            Shape(R(-74, -142, 22, 44), white, 9f * scale);
            float glowPulse = 0.25f + 0.1f * Mathf.Sin(t * 5f);
            Shape(R(-86, -262, 26, 134), new Color(cyan.r, cyan.g, cyan.b, glowPulse), 13f * scale);
            Shape(R(-78, -256, 10, 122), cyan, 5f * scale);
            Shape(R(-76, -252, 4, 110), new Color(1f, 1f, 1f, 0.7f), 2f * scale);
            Shape(R(-82, -132, 22, 20), cyan, 5f * scale);
            GUI.matrix = keep;
        }

        /// <summary>A ring of small dots, lit clockwise from the top for 'fraction' (cooldowns, timers) — white only.</summary>
        public static void Arc(Vector2 center, float radius, float fraction, float alpha = 1f, int segments = 44, float dot = 3.4f)
        {
            if (Event.current.type != EventType.Repaint) return;
            int lit = Mathf.RoundToInt(Mathf.Clamp01(fraction) * segments);
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                var c = center + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * radius;
                float d = i < lit ? dot : dot * 0.6f;
                GUI.DrawTexture(new Rect(c.x - d * 0.5f, c.y - d * 0.5f, d, d), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                    White(i < lit ? alpha : alpha * 0.25f), 0f, d * 0.5f);
            }
        }

        /// <summary>A keycap: rounded outline with the key's label (the &lt;kbd&gt; look).</summary>
        public static float Key(float x, float centerY, string label)
        {
            float w = Mathf.Max(24f, Measure(label, UIKit.Face.Heavy, 11, 0f) + 14f);
            var r = new Rect(x, centerY - 10f, w, 20f);
            Box(r, W50, 1f, 4f);
            Text(r, label, UIKit.Face.Heavy, 11, 1f);
            return w;
        }

        public static bool Click(Rect r)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition)) return false;
            e.Use();
            return true;
        }

        public static bool Button(Rect r, string label, bool focused = false, int cut = 0,
            bool primary = false, bool bright = false, bool enabled = true, int size = 16, string sub = null, int shape = -1)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            bool lit = enabled && (hover || focused);
            var surface = r;
            if (hover) surface.y -= 2f;
            if (primary && enabled) ActionSurface(surface, lit);
            else Tile(surface, cut, lit: lit, muted: !enabled, bright: bright, shapeOverride: shape);
            float keep = ShadowAlpha;
            ShadowAlpha = primary ? 0f : 0.3f;
            var ink = !enabled ? Muted : primary ? ActionInk : Ink;
            var labelRect = new Rect(surface.x + 8f, surface.y, surface.width - 16f, surface.height);
            Text(labelRect, label.ToUpperInvariant(), UIKit.Face.Display, size, ink, 0.025f, yOffset: sub == null ? 0 : -8f);
            if (sub != null) Text(labelRect, sub, UIKit.Face.Heavy, 12, ink, yOffset: 10f);
            ShadowAlpha = keep;
            if (focused && enabled) FocusRing(r);
            return enabled && Click(r);
        }
    }
}
