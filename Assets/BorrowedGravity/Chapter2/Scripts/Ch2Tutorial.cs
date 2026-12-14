using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Chapter 2's first minute: one control at a time, like Chapter 1's first level. Each step shows the key(s)
    /// and a short line, and ticks off as soon as the player actually does it (works the same on phones).
    /// </summary>
    public sealed class Ch2Tutorial
    {
        sealed class Step
        {
            public string[] keys, touchKeys;
            public string text, touchText;
        }

        static readonly Step[] Steps =
        {
            new Step { keys = new[] { "W", "A", "S", "D" }, text = "Press W A S D to walk around", touchKeys = new[] { "STICK" }, touchText = "Use the left stick to walk around" },
            new Step { keys = new[] { "MOUSE" }, text = "Move the mouse to look around", touchKeys = new[] { "DRAG" }, touchText = "Drag on the right side to look around" },
            new Step { keys = new[] { "SPACE" }, text = "Press SPACE to jump", touchKeys = new[] { "JUMP" }, touchText = "Tap JUMP to jump" },
            new Step { keys = new[] { "RIGHT CLICK" }, text = "Hold RIGHT CLICK to aim through the red dot", touchKeys = new[] { "AIM" }, touchText = "Tap AIM to look through the red dot" },
            new Step { keys = new[] { "LEFT CLICK" }, text = "LEFT CLICK to shoot", touchKeys = new[] { "FIRE" }, touchText = "Hold FIRE to shoot" },
            new Step { keys = new[] { "R" }, text = "Press R to reload", touchKeys = new[] { "R" }, touchText = "Tap R to reload" },
            new Step { keys = new[] { "E" }, text = "Press E to turn your shield on or off", touchKeys = new[] { "E" }, touchText = "Tap E to turn your shield on or off" },
            new Step { keys = new[] { "Q" }, text = "Press Q to turn the gun torch on or off", touchKeys = new[] { "Q" }, touchText = "Tap Q to turn the gun torch on or off" },
        };

        readonly PlayerController player;
        readonly Ch2LaserGun gun;
        readonly Ch2Shield shield;
        int step;
        float doneAt = -1f, turned, lastYaw;
        Vector3 startPos;
        int startAmmo;
        bool startShield, startTorch;

        public bool Done => step >= Steps.Length;

        public Ch2Tutorial(PlayerController player, Ch2LaserGun gun, Ch2Shield shield)
        {
            this.player = player;
            this.gun = gun;
            this.shield = shield;
            Begin();
        }

        void Begin()
        {
            startPos = player.transform.position;
            startAmmo = gun.Ammo;
            startShield = shield != null && shield.Up;
            startTorch = gun.TorchOn;
            turned = 0f;
            lastYaw = Yaw;
            doneAt = -1f;
        }

        float Yaw => gun.view != null ? gun.view.transform.eulerAngles.y : 0f;

        bool Completed()
        {
            switch (step)
            {
                case 0: return Vector3.ProjectOnPlane(player.transform.position - startPos, Vector3.up).magnitude > 2.5f;
                case 1:
                    turned += Mathf.Abs(Mathf.DeltaAngle(lastYaw, Yaw));
                    lastYaw = Yaw;
                    return turned > 70f;
                case 2: return !player.IsGrounded && player.GetComponent<Rigidbody>().linearVelocity.y > 1.5f;
                case 3: return Ch2LaserGun.Aim > 0.9f;
                case 4: return gun.Ammo < startAmmo;
                case 5: return gun.Reloading || gun.Ammo == gun.magazineSize && startAmmo < gun.magazineSize;
                case 6: return shield != null && shield.Up != startShield;
                case 7: return gun.TorchOn != startTorch;
            }
            return true;
        }

        public void Update()
        {
            if (Done) return;
            if (doneAt < 0f)
            {
                if (Completed())
                {
                    doneAt = Time.unscaledTime;
                    Sfx.Play(SfxId.Tick, 0.6f, 1.3f);
                }
                return;
            }
            if (Time.unscaledTime - doneAt < 0.7f) return;
            step++;
            if (Done) Sfx.Play(SfxId.Success, 0.5f, 1.2f);
            else Begin();
        }

        public void Draw(float w, float h)
        {
            if (Done) return;
            var s = Steps[step];
            bool touch = ControlWords.Touch;
            string[] keys = touch ? s.touchKeys : s.keys;
            string text = touch ? s.touchText : s.text;
            bool ticked = doneAt >= 0f;

            float pw = Mathf.Min(w - 40f, 480f);
            var card = new Rect((w - pw) * 0.5f, h - 150f, pw, 118f);
            MenuStyle.Glass(card);
            MenuStyle.Text(new Rect(card.x, card.y + 10f, pw, 14f), $"CONTROLS · STEP {step + 1} OF {Steps.Length}", UIKit.Face.Heavy, 11, MenuStyle.Kicker, 0.12f);

            // the keys, centred
            float total = 0f;
            foreach (var k in keys) total += KeyWidth(k) + 6f;
            float x = card.center.x - total * 0.5f, cy = card.y + 48f;
            foreach (var k in keys) x += MenuStyle.Key(x, cy, k) + 6f;

            var line = new Rect(card.x + 16f, card.y + 70f, pw - 32f, 22f);
            if (ticked)
                MenuStyle.Text(line, "Nice!", UIKit.Face.Display, 18, new Color(0.45f, 1f, 0.6f));
            else
                MenuStyle.Text(line, text, UIKit.Face.Heavy, 15, MenuStyle.Ink, 0.02f);

            // progress pips
            float pip = 8f, gap = 6f, px = card.center.x - (Steps.Length * (pip + gap) - gap) * 0.5f;
            for (int i = 0; i < Steps.Length; i++)
            {
                var c = i < step || (i == step && ticked) ? new Color(0.45f, 1f, 0.6f) : i == step ? MenuStyle.Focus : new Color(1f, 1f, 1f, 0.25f);
                UIKit.Fill(new Rect(px + i * (pip + gap), card.yMax - 16f, pip, 4f), c);
            }
        }

        static float KeyWidth(string label) => Mathf.Max(30f, label.Length * 9f + 16f);
    }
}
