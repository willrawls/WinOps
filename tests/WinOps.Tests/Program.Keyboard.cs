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
