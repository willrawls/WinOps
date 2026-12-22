using WinOps;

internal static partial class Program
{
    private static void HotkeySequenceChecks()
    {
        static Hotkey Key(char key) => new(7, key);
        Test("Sequence inherits modifiers on every key and preserves configured arguments", () =>
        {
            var binding = Configuration.Parse(@"Ctrl+Shift+Alt+1+R=CopyNewFilesToRight(C:\Source,D:\Destination)").Single();
            Equal(binding.Keys.Count, 2); Equal(binding.Hotkey, Key('1')); Equal(binding.Keys[1], Key('R'));
            var matcher = new HotkeySequenceMatcher([binding]);
            Equal(matcher.Press(Key('1'), 0), null); Equal(matcher.IsPending, true);
            var result = matcher.Press(Key('R'), 100)!;
            Equal(result.ActionName, "CopyNewFilesToRight"); Equal(result.Arguments[0], @"C:\Source"); Equal(result.Arguments[1], @"D:\Destination");
            Equal(matcher.IsPending, false);
            Equal(Configuration.Parse(binding.ConfigLine).Single().Keys[1], Key('R'));
        });
        Test("Repeated key sequences require two or three strokes and execute once", () =>
        {
            foreach (var text in new[] { "1+1", "1+1+1" })
            {
                var binding = Configuration.Parse("Ctrl+Shift+Alt+" + text + "=Copy").Single();
                var matcher = new HotkeySequenceMatcher([binding]);
                for (var i = 0; i < binding.Keys.Count - 1; i++) Equal(matcher.Press(Key('1'), i * 100), null);
                Equal(matcher.Press(Key('1'), 400)!.ActionName, "Copy"); Equal(matcher.IsPending, false);
                Equal(matcher.Press(Key('1'), 500), null);
            }
        });
        Test("Auto-repeat does not start, complete or prolong a sequence", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+1=Copy"));
            Equal(matcher.Press(Key('1'), 0, isRepeat: true), null); Equal(matcher.IsPending, false);
            matcher.Press(Key('1'), 0); Equal(matcher.Press(Key('1'), 1400, isRepeat: true), null);
            Equal(matcher.Expire(1500), true); Equal(matcher.IsPending, false);
        });
        Test("Three-key sequence waits for each distinct step", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+R+N=Copy"));
            Equal(matcher.Press(Key('1'), 0), null); Equal(matcher.Press(Key('R'), 1400), null);
            Equal(matcher.NextKeys.Single(), Key('N')); Equal(matcher.Press(Key('N'), 2800)!.ActionName, "Copy");
        });
        Test("Shared prefixes branch on the next key without reserving unrelated continuations", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+R=Right\nCtrl+Shift+Alt+1+Q=Quit"));
            matcher.Press(Key('1'), 0); Equal(matcher.NextKeys.Count, 2);
            Equal(matcher.Press(Key('Q'), 100)!.ActionName, "Quit"); Equal(matcher.NextKeys.Count, 0);
        });
        Test("Sequence tail also bound as a single shortcut only runs the sequence when armed", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+R=Copy\nCtrl+Shift+Alt+R=Reports"));
            Equal(matcher.Press(Key('R'), 0)!.ActionName, "Reports");
            matcher.Press(Key('1'), 100); Equal(matcher.Press(Key('R'), 200)!.ActionName, "Copy");
        });
        Test("Sequence timeout resets before processing a late next key", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+R=Copy\nCtrl+Shift+Alt+R=Reports"));
            matcher.Press(Key('1'), 0); Equal(matcher.Expire(1499), false);
            Equal(matcher.Press(Key('R'), 1500)!.ActionName, "Reports"); Equal(matcher.IsPending, false);
        });
        Test("Wrong chord cancels pending recognition and can begin a different binding", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+R=Copy\nCtrl+Shift+Alt+Q+N=Other"));
            matcher.Press(Key('1'), 0); matcher.Press(Key('Q'), 100); Equal(matcher.Press(Key('N'), 200)!.ActionName, "Other");
            matcher.Press(Key('1'), 300); Equal(matcher.Press(new Hotkey(3, 'R'), 400), null); Equal(matcher.IsPending, false);
        });
        Test("Explicit reset clears pending input for Stop and reload", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+1+R=Copy"));
            matcher.Press(Key('1'), 0); matcher.Reset(); Equal(matcher.NextKeys.Count, 0); Equal(matcher.Press(Key('R'), 100), null);
        });
        Test("Matcher snapshots mutable binding sequences", () =>
        {
            var keys = new[] { Key('1'), Key('R') };
            var args = new[] { "source", "destination" };
            var matcher = new HotkeySequenceMatcher([new Binding(keys[0], "Ctrl+Shift+Alt+1+R", "Copy") { Sequence = keys, Arguments = args }]);
            keys[1] = Key('Q'); args[0] = "changed";
            matcher.Press(Key('1'), 0); Equal(matcher.Press(Key('R'), 100)!.Arguments[0], "source");
        });
        Test("Single-key bindings remain immediate and non-key bindings are ignored", () =>
        {
            var matcher = new HotkeySequenceMatcher(Configuration.Parse("Ctrl+Shift+Alt+R=Reports\n=Manual"));
            Equal(matcher.Press(Key('R'), 0)!.ActionName, "Reports"); Equal(matcher.IsPending, false);
        });
        Test("Alias/modifier-order duplicate sequences are rejected", () =>
            Throws<FormatException>(() => Configuration.Parse("Ctrl+Alt+Equals+R=A\nAlt+Control+OemPlus+R=B"), "Duplicate"));
        foreach (var text in new[] { "Ctrl+Alt+1=A\nCtrl+Alt+1+R=B", "Ctrl+Alt+1+R=A\nCtrl+Alt+1=B", "Ctrl+Alt+1+R=A\nCtrl+Alt+1+R+N=B" })
            Test("Reject ambiguous whole-shortcut prefixes " + text.Replace('\n', ' '), () => Throws<FormatException>(() => Configuration.Parse(text), "Ambiguous"));
        foreach (var text in new[] { "Ctrl+Alt+1+R+N+M", "1+R", "Ctrl++R", "Ctrl+1+Alt+R", "Ctrl+Ctrl+1+R", "Ctrl+1+F12", "Ctrl+1+Bogus" })
            Test("Reject invalid sequence " + text, () => Throws<FormatException>(() => Configuration.Parse(text + "=Copy")));
        Test("Sequence conflicts and advertised shortcuts inspect the whole binding", () =>
        {
            var sequence = B("Ctrl+Alt+1+R=Copy");
            Equal(BindingConflicts.Overlap(sequence, B("Ctrl+Alt+1+Q=Other")), false);
            Equal(BindingConflicts.Overlap(sequence, B("Ctrl+Alt+1=Other")), true);
            Equal(BindingConflicts.Overlap(sequence, B("HotkeyMouse:Ctrl+Alt+R+LeftClick=Mouse")), true);
            Equal(ShortcutText.MatchesBinding("Ctrl+R", sequence), false);
            Equal(ShortcutText.MatchesBinding("Ctrl+Alt+R", sequence), true);
            Equal(ShortcutText.MatchesBinding("Alt+Control+1+R", sequence), true);
            Equal(ShortcutText.MatchesBinding("Ctrl+Alt+1+Q", sequence), false);
        });
        Test("Sequence punctuation aliases and repeated Equals keys survive config separators", () =>
        {
            var binding = B("Ctrl+Alt+=+==Copy"); Equal(binding.Keys.Count, 2);
            Equal(binding.Keys[0], Hotkey.Parse("Ctrl+Alt+Equals")); Equal(binding.Keys[1], binding.Keys[0]);
        });
    }
}
