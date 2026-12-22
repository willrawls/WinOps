using WinOps;

internal static partial class Program
{
    private static void ConfigurationEditorChecks()
    {
        Test("Configuration table projects LF, CRLF and manual rows without comments", () =>
        {
            var rows = ConfigurationDocument.Rows("# keep\n\nCtrl+Alt+1+R=Copy(\"C:\\A=B\",\"D:\\A,B\")\r\n=Manual\n; note\rCtrl+Alt+S=Snapshot");
            Equal(rows.Count, 3); Equal(rows[0].Line, 3); Equal(rows[0].Trigger, "Ctrl+Alt+1+R"); Equal(rows[0].Binding!.Arguments[0], @"C:\A=B");
            Equal(rows[1].Trigger, "Manual"); Equal(rows[2].Line, 6);
        });
        Test("Configuration replacement preserves comments, unrelated rows and mixed newlines", () =>
        {
            var original = "# comment\r\nCtrl+Alt+A=One\n\nCtrl+Alt+B=Two\r\n; footer";
            var updated = ConfigurationDocument.Replace(original, ConfigurationDocument.Rows(original)[0], B("Ctrl+Alt+C+C=Three(x,y)"));
            Equal(updated, "# comment\r\nCtrl+Alt+C+C=Three(\"x\",\"y\")\n\nCtrl+Alt+B=Two\r\n; footer");
        });
        Test("Malformed config rows remain visible and can be repaired", () =>
        {
            var original = "# preserved\nCtrl+Bogus=Bad\n"; var row = ConfigurationDocument.Rows(original).Single();
            Equal(row.Binding, null); Equal(row.Error == null, false);
            Contains(row.Error!, "(2)");
            Equal(Configuration.Parse(ConfigurationDocument.Replace(original, row, B("Ctrl+Alt+A=Good"))).Single().ActionName, "Good");
        });
        Test("Editing a stale or missing configuration row is rejected", () =>
        {
            var row = ConfigurationDocument.Rows("Ctrl+Alt+A=One").Single();
            Throws<InvalidOperationException>(() => ConfigurationDocument.Replace("Ctrl+Alt+B=Other", row, B("Ctrl+Alt+C=New")), "changed");
            Throws<InvalidOperationException>(() => ConfigurationDocument.Replace("", row, B("Ctrl+Alt+C=New")), "no longer exists");
        });
        Test("Edited duplicate sequences are rejected by full configuration validation", () =>
        {
            var text = "Ctrl+Alt+A=One\nCtrl+Alt+B=Two";
            var edited = ConfigurationDocument.Replace(text, ConfigurationDocument.Rows(text)[1], B("Ctrl+Alt+A+R=Two"));
            Throws<FormatException>(() => Configuration.Parse(edited), "Ambiguous");
        });
        Test("Restricted editor builds three-key and repeated-key shortcuts", () =>
        {
            Equal(EditorShortcut.Build(7, ["1", "R", "N"]), "Ctrl+Shift+Alt+1+R+N");
            Equal(EditorShortcut.Build(3, ["1", "1"]), "Ctrl+Alt+1+1");
            Equal(EditorShortcut.Build(10, ["A"]), "Ctrl+Win+A");
        });
        Test("All punctuation symbols map to supported physical keys", () =>
        {
            foreach (var choice in EditorShortcut.Choices)
            {
                var text = EditorShortcut.Build(choice.NeedsShift ? 6u : 2u, [choice.Label]);
                Equal(HotkeySequence.Parse(text).Count, 1);
            }
            Equal(EditorShortcut.Build(6, ["{", ":", "?"]), "Ctrl+Shift+LeftBracket+Semicolon+Slash");
            Equal(EditorShortcut.Build(6, ["+", "\"", ">"]), "Ctrl+Shift+Equals+Quote+Period");
            Throws<FormatException>(() => EditorShortcut.Build(2, ["?"]), "requires Shift");
        });
        foreach (var key in new[] { "F1", "F24", "CapsLock", "NumLock", "ScrollLock", "Space", "Enter", "Escape", "Left", "Numpad1", "Control", "" })
            Test("Restricted editor disallows " + key, () => Throws<FormatException>(() => EditorShortcut.Build(3, [key])));
        Test("Restricted editor rejects absent keys, excess keys and missing modifiers", () =>
        {
            Throws<FormatException>(() => EditorShortcut.Build(3, [])); Throws<FormatException>(() => EditorShortcut.Build(3, ["A", "B", "C", "D"]));
            Throws<FormatException>(() => EditorShortcut.Build(0, ["A"]));
            Equal(EditorShortcut.ForKey(Hotkey.Parse("Ctrl+F1")), null);
            Equal(EditorShortcut.ForKey(Hotkey.Parse("Ctrl+Equals"))!.Label, "=");
        });
    }
}
