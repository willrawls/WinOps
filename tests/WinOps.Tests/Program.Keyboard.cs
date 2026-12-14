// Checks virtual selection state without injecting physical input.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using WinOps;

internal static partial class Program
{
    // These tests operate on configuration controls, never on the user's physical keyboard or mouse.
    private static void KeyboardChecks(string[] args)
    {
        Check("Lock and system keys are regular keys; only Windows-supported modifiers are accepted", () =>
        {
            Equal(Hotkey.Parse("Ctrl+CapsLock").VirtualKey, 0x14u);
            Equal(Hotkey.Parse("Alt+NumLock").VirtualKey, 0x90u);
            Equal(Hotkey.Parse("Shift+ScrollLock").VirtualKey, 0x91u);
            Equal(Hotkey.Parse("Ctrl+PrintScreen").VirtualKey, 0x2Cu);
            Throws(() => Hotkey.Parse("CapsLock+C"));
            Throws(() => Hotkey.Parse("Ctrl+A+B"));
        });
        if (!args.Contains("--ui")) return;
        Check("QWERTY selector allows one regular key, independent modifiers, synchronized copies and Clear", () =>
        {
            using var form = new Form { Width = 1200, Height = 650 };
            using var keyboard = new ShortcutKeyboard(); form.Controls.Add(keyboard); form.Show(); Application.DoEvents();
            // Include the far-right controls: selection tests alone would miss an oversized/clipped layout.
            var viewport = keyboard.RectangleToScreen(keyboard.ClientRectangle);
            foreach (var name in new[] { "ClearKey", "Key_Backspace", "Key_Enter", "RightCtrlModifier" })
            {
                var control = keyboard.Controls.Find(name, true).Single();
                if (!viewport.Contains(control.RectangleToScreen(control.ClientRectangle))) throw new Exception(name + " is outside the keyboard viewport.");
            }
            Equal(keyboard.SelectedKey, null); Equal(keyboard.Modifiers, 3u);
            var f13 = keyboard.Controls.Find("Key_F13", true).Single(); var f1 = keyboard.Controls.Find("Key_F1", true).Single();
            var upper = f13.RectangleToScreen(f13.ClientRectangle); var lower = f1.RectangleToScreen(f1.ClientRectangle);
            if (upper.Bottom > lower.Top || upper.Left != lower.Left) throw new Exception("F13 must align above F1.");
            Equal(keyboard.Controls.Find("Key_NumLock", true).Length, 0); Equal(keyboard.Controls.Find("Key_ScrollLock", true).Length, 0);
            Equal(keyboard.Controls.Find("Key_Numpad0", true).Length, 0);
            for (var number = 1; number <= 9; number++)
            {
                var key = keyboard.Controls.Find("Key_Numpad" + number, true).Single(); var grid = (TableLayoutPanel)key.Parent!;
                Equal(grid.GetPositionFromControl(key), new TableLayoutPanelCellPosition((number - 1) % 3, (number - 1) / 3));
                Equal(key.Text, number.ToString());
                if (!grid.RectangleToScreen(grid.ClientRectangle).Contains(key.RectangleToScreen(key.ClientRectangle))) throw new Exception("Number pad key is clipped.");
            }
            if (Math.Abs(form.Font.SizeInPoints - keyboard.Font.SizeInPoints - 1) > 0.01) throw new Exception("Keyboard font is not one point smaller.");
            keyboard.SelectKey("Q"); keyboard.SelectKey("W");
            Equal(((CheckBox)keyboard.Controls.Find("Key_Q", true).Single()).Checked, false);
            Equal(((CheckBox)keyboard.Controls.Find("Key_W", true).Single()).Checked, true);
            keyboard.Modifiers = 15;
            Equal(keyboard.GestureText, "Ctrl+Shift+Alt+Win+W");
            ((CheckBox)keyboard.Controls.Find("ShiftModifier", true).Single()).Checked = false;
            Equal(((CheckBox)keyboard.Controls.Find("RightShiftModifier", true).Single()).Checked, false);
            keyboard.SelectKey("CapsLock"); Equal(keyboard.GestureText, "Ctrl+Alt+Win+CapsLock");
            ((Button)keyboard.Controls.Find("ClearKey", true).Single()).PerformClick();
            Equal(keyboard.SelectedKey, null); Equal(keyboard.Modifiers, 11u);
            Contains(((Label)keyboard.Controls.Find("SelectedShortcut", true).Single()).Text, "no regular key");
            Equal(((CheckBox)keyboard.Controls.Find("Key_F12", true).Single()).Enabled, false);
            Throws(() => keyboard.SelectKey("F12"));
            form.Close();
        });
    }
}
