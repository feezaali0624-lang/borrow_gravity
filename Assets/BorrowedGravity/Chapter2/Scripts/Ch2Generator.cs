using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// "Turn on the generator" in the hangar where the chapter starts. The bay starts on red emergency light; hold E
    /// (or the on-screen button) at the console to spin the generator back up. When it is done the lights come
    /// back bank by bank from the console outwards and the station shows POWER RESTORED. The bay's locker can only
    /// be opened once the power is back.
    /// </summary>
    public class Ch2Generator : MonoBehaviour
    {
        public const float HoldTime = 2.4f;
        const float Range = 2.8f;

        public static Ch2Generator Instance { get; private set; }
        public bool Restored { get; private set; }
        public bool PlayerNear { get; private set; }
        public float Progress => hold / HoldTime;

        Ch2Station station;
        Transform player;
        Light glow;
        MeshRenderer screen;
        float hold, humTimer;
        bool touchHold;

        public static Ch2Generator Spawn(Ch2Station station, Transform player, Vector3 position, float yaw)
        {
            var root = new GameObject("Generator console");
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var prefab = Resources.Load<GameObject>("Ch2Props/Generator");
            if (prefab != null)
            {
                var model = Instantiate(prefab, root.transform, false);
                model.name = "Model";
            }
            else
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.transform.SetParent(root.transform, false);
                box.transform.localPosition = Vector3.up * 0.9f;
                box.transform.localScale = new Vector3(1.1f, 1.8f, 0.8f);
            }
            var gen = root.AddComponent<Ch2Generator>();
            gen.station = station;
            gen.player = player;
            return gen;
        }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            // status light on the console: red while down, cyan once running
            var lightGo = new GameObject("Status light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.9f, 0.9f);
            glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 6f;
            glow.color = new Color(1f, 0.15f, 0.1f);
            glow.intensity = 2.5f;
            glow.shadows = LightShadows.None;

            // a glowing screen panel on the console's front
            var holder = new GameObject("Screen");
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = new Vector3(0f, 1.45f, 0.56f);
            holder.transform.localRotation = Quaternion.Euler(-15f, 180f, 0f);
            screen = Ch2Fx.GlowQuad(holder.transform, new Color(1f, 0.3f, 0.15f), 1.4f, 1f, null);
            screen.transform.localScale = new Vector3(0.62f, 0.4f, 1f);
            screen.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.HideAndDontSave };
            if (Restored) SetScreen(new Color(0.3f, 0.95f, 1f) * 2f);
            else SetScreen(new Color(1f, 0.25f, 0.12f) * 1.6f);
        }

        void SetScreen(Color c)
        {
            if (screen != null) screen.sharedMaterial.SetColor("_BaseColor", c);
        }

        void Update()
        {
            if (player == null || station == null) return;
            float t = Time.time;
            if (Restored)
            {
                glow.color = new Color(0.3f, 0.9f, 1f);
                glow.intensity = 2.2f + Mathf.Sin(t * 3f) * 0.3f;
                return;
            }
            PlayerNear = station.CombatActive && (player.position - transform.position).sqrMagnitude < Range * Range;
            bool holding = PlayerNear && ((Keyboard.current != null && Keyboard.current.eKey.isPressed) || touchHold);
            if (holding)
            {
                if (hold == 0f) Ch2Audio.PlayAt(Ch2Sound.Charge, transform.position + Vector3.up, 0.8f, 30f);
                hold += Time.deltaTime;
                humTimer -= Time.deltaTime;
                if (humTimer <= 0f) { humTimer = 0.32f - Progress * 0.18f; Ch2Audio.PlayAt(Ch2Sound.MagIn, transform.position + Vector3.up, 0.4f + Progress * 0.4f, 25f); }
                if (Random.value < 0.25f) Ch2Fx.Impact(transform.position + transform.rotation * new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0.6f, 2.4f), 0.5f), transform.forward, new Color(0.4f, 0.9f, 1f), true, 0.5f);
                if (hold >= HoldTime) Restore();
            }
            else hold = Mathf.MoveTowards(hold, 0f, Time.deltaTime * 2f);
            // the status light blinks red while the power is down, faster as you spin it up
            float blink = Mathf.Repeat(t * (1.2f + Progress * 6f), 1f) < 0.5f ? 1f : 0.2f;
            glow.intensity = 2.6f * blink;
            SetScreen(Color.Lerp(new Color(1f, 0.25f, 0.12f), new Color(0.3f, 0.9f, 1f), Progress) * (1.2f + blink * 0.6f));
        }

        internal void SetPowered()
        {
            Restored = true;
            hold = HoldTime;
            SetScreen(new Color(0.3f, 0.95f, 1f) * 2f);
        }

        void Restore()
        {
            SetPowered();
            Ch2Audio.PlayAt(Ch2Sound.Explosion, transform.position + Vector3.up, 0.45f, 60f);
            Sfx.Play(SfxId.Success, 0.7f, 0.9f);
            station.OnPowerRestored(transform.position);
        }

        /// <summary>The world-space prompt and hold bar; called from the station HUD.</summary>
        public void DrawPrompt(float w, float h)
        {
            if (Restored || !station.CombatActive) { touchHold = false; return; }
            if (!PlayerNear) { touchHold = false; return; }
            var bar = new Rect((w - 360f) * 0.5f, h * 0.62f, 360f, 54f);
            MenuStyle.Glass(bar);
            string label = (ControlWords.Touch ? "HOLD" : "HOLD E") + " · TURN ON THE GENERATOR";
            MenuStyle.Text(new Rect(bar.x, bar.y + 8f, bar.width, 20f), label, UIKit.Face.Heavy, 14, MenuStyle.Ink, 0.06f);
            MenuStyle.Progress(new Rect(bar.x + 24f, bar.y + 36f, bar.width - 48f, 6f), Progress);
            // phones: the bar itself is the hold button
            touchHold = false;
            var ts = Touchscreen.current;
            if (ts != null)
            {
                float scale = Screen.height / h;
                foreach (var touch in ts.touches)
                {
                    if (!touch.press.isPressed) continue;
                    var p = touch.position.ReadValue();
                    var gui = new Vector2(p.x / scale, (Screen.height - p.y) / scale);
                    if (bar.Contains(gui)) touchHold = true;
                }
            }
        }
    }
}
