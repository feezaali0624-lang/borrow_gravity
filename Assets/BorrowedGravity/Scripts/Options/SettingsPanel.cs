using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity
{
    /// <summary>Device-local options shared by the title screen and pause menu.</summary>
    public static class SettingsPanel
    {
        const int Rows = 4;
        static int selected;
        static readonly string[] Labels = { "MOVEMENT", "MUSIC", "MENU SOUNDS", "TOUCH CONTROLS" };

        static void Change(int i, int d)
        {
            switch (i)
            {
                case 0:
                    ControlSettings.Movement = ControlSettings.Movement == MoveStyle.Joystick ? MoveStyle.Arrows : MoveStyle.Joystick;
                    break;
                case 1: SoundSettings.Music += d * SoundSettings.Step; break;
                case 2: SoundSettings.MenuSounds = !SoundSettings.MenuSounds; break;
                case 3: VirtualControls.Visible = !VirtualControls.Visible; break;
            }
            Sfx.PlayMenu(SfxId.Tick, 0.7f, 1.2f);
        }

        static string Value(int i)
        {
            switch (i)
            {
                case 0: return ControlSettings.Movement == MoveStyle.Joystick ? "JOYSTICK" : "ARROWS";
                case 1: return Mathf.RoundToInt(SoundSettings.Music * 100f) + "%";
                case 2: return SoundSettings.MenuSounds ? "ON" : "OFF";
                default: return VirtualControls.Visible ? "ON" : "OFF";
            }
        }

        public static bool HandleKeys()
        {
            if (PlayerKeys.Pressed(Key.Escape) || PlayerKeys.Pressed(Key.Enter) || PlayerKeys.Pressed(Key.NumpadEnter)) return true;
            if (PlayerKeys.Pressed(Key.W) || PlayerKeys.Pressed(Key.UpArrow)) { selected = (selected + Rows - 1) % Rows; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
            if (PlayerKeys.Pressed(Key.S) || PlayerKeys.Pressed(Key.DownArrow)) { selected = (selected + 1) % Rows; Sfx.PlayMenu(SfxId.Tick, 0.5f); }
            if (PlayerKeys.Pressed(Key.A) || PlayerKeys.Pressed(Key.LeftArrow)) Change(selected, -1);
            if (PlayerKeys.Pressed(Key.D) || PlayerKeys.Pressed(Key.RightArrow)) Change(selected, 1);
            return false;
        }

        public static bool Draw(float w, float h)
        {
            float width = Mathf.Min(w * 0.92f, 510f);
            const float height = 470f, rowHeight = 67f;
            var card = new Rect((w - width) * 0.5f, (h - height) * 0.5f, width, height);
            MenuStyle.Panel(card);
            float x = card.x + 24f, inner = width - 48f;
            MenuStyle.Text(new Rect(x, card.y + 24f, inner, 42f), "OPTIONS", UIKit.Face.Display, 34, 1f, align: TextAnchor.MiddleLeft);

            for (int i = 0; i < Rows; i++)
            {
                var row = new Rect(x, card.y + 84f + i * 75f, inner, rowHeight);
                if (row.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseMove) selected = i;
                MenuStyle.Glass(row, 8f);
                if (selected == i) MenuStyle.Box(row, 0.5f, 1f, 8f);
                if (MenuStyle.Button(new Rect(row.x + 9f, row.y + 9f, 48f, 49f), "‹", cut: 3, size: 25)) { selected = i; Change(i, -1); }
                if (MenuStyle.Button(new Rect(row.xMax - 57f, row.y + 9f, 48f, 49f), "›", cut: 1, size: 25)) { selected = i; Change(i, 1); }
                MenuStyle.Text(new Rect(row.x, row.y + 7f, row.width, 15f), Labels[i], UIKit.Face.Heavy, 11, 0.92f, 0.09f);
                MenuStyle.Text(new Rect(row.x, row.y + 23f, row.width, 26f), Value(i), UIKit.Face.Display, 18, 1f);
                if (i == 1)
                {
                    float barWidth = Mathf.Min(inner - 132f, 182f);
                    MenuStyle.Progress(new Rect(row.center.x - barWidth * 0.5f, row.y + 51f, barWidth, 5f), SoundSettings.Music);
                }
            }

            return MenuStyle.Button(new Rect(card.xMax - 150f, card.yMax - 65f, 126f, 46f), "Save", primary: true);
        }
    }
}
