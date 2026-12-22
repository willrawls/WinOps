// Windows CI only: real reservations, message routing and (opt-in desktop) no-repeat delivery.
using System.Reflection;
using WinOps;
using Binding = WinOps.Binding;

internal static partial class Program
{
    private static int SequenceKeyId(HotkeyWindow window, Hotkey key)
    {
        var roots = (Dictionary<Hotkey, (int Id, Binding Binding)>)typeof(HotkeyWindow).GetField("_registered", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        if (roots.TryGetValue(key, out var value)) return value.Id;
        var temporary = (Dictionary<Hotkey, int>)typeof(HotkeyWindow).GetField("_temporary", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        return temporary[key];
    }
    private static void SequenceStroke(HotkeyWindow window, Hotkey key)
    { PostMessage(window.Handle, 0x312, SequenceKeyId(window, key), 0); Application.DoEvents(); }

    private static void SequenceIntegrationChecks(string[] args)
    {
        Check("Sequence registrations share prefixes, release tails and preserve arguments", () =>
        {
            var bindings = Configuration.Parse("Ctrl+Shift+Alt+F19+F20=Copy(source,destination)\nCtrl+Shift+Alt+F19+F21+F22=Other(a,b)");
            using var owner = new HotkeyWindow(); owner.Apply(bindings);
            var received = new List<Binding>(); owner.Pressed += received.Add;
            Equal(owner.Count, 1); Equal(owner.OwnedKeys.Count, 1);
            // A continuation is available to another owner while no prefix is pending.
            using (var probe = new HotkeyWindow()) probe.Apply(Configuration.Parse("Ctrl+Shift+Alt+F20=Tail"));
            var prefix = bindings[0].Keys[0];
            SequenceStroke(owner, prefix); Equal(received.Count, 0); Equal(owner.OwnedKeys.Count, 3);
            SequenceStroke(owner, bindings[1].Keys[1]); Equal(received.Count, 0); Equal(owner.OwnedKeys.Contains(bindings[0].Keys[1]), false);
            SequenceStroke(owner, bindings[1].Keys[2]); Equal(received.Single().ActionName, "Other"); Equal(received[0].Arguments[1], "b");
            Equal(owner.OwnedKeys.Count, 1);
            SequenceStroke(owner, prefix); SequenceStroke(owner, bindings[0].Keys[1]);
            Equal(received[1].ActionName, "Copy"); Equal(received[1].Arguments[0], "source");
            SequenceStroke(owner, prefix); PumpUntil(() => owner.OwnedKeys.Count == 1); Equal(received.Count, 2);
            SequenceStroke(owner, prefix); owner.Apply([]); Equal(owner.OwnedKeys.Count, 0);
        });
        Check("Repeated-key routing and failed reload retain working registrations", () =>
        {
            using var owner = new HotkeyWindow(); var repeated = Configuration.Parse("Ctrl+Shift+Alt+F19+F19=Repeated");
            owner.Apply(repeated); var received = new List<Binding>(); owner.Pressed += received.Add;
            SequenceStroke(owner, repeated[0].Hotkey); Equal(received.Count, 0);
            using (var occupied = new HotkeyWindow())
            {
                occupied.Apply(Configuration.Parse("Ctrl+Shift+Alt+F20=Occupied"));
                Throws(() => owner.Apply(Configuration.Parse("Ctrl+Shift+Alt+F19+F20=Copy")), "Cannot register sequence key");
            }
            // A failed reload cancels partial input but retains the previous complete binding table.
            SequenceStroke(owner, repeated[0].Hotkey); Equal(received.Count, 0);
            SequenceStroke(owner, repeated[0].Hotkey); Equal(received.Single().ActionName, "Repeated");
        });
        Check("A continuation claimed after startup cancels without executing", () =>
        {
            var binding = Configuration.Parse("Ctrl+Shift+Alt+F19+F20=Copy").Single();
            using var owner = new HotkeyWindow(); owner.Apply([binding]);
            var executed = false; string? failure = null; owner.Pressed += _ => executed = true; owner.SequenceFailed += message => failure = message;
            using (var other = new HotkeyWindow())
            {
                other.Apply(Configuration.Parse("Ctrl+Shift+Alt+F20=Other")); SequenceStroke(owner, binding.Hotkey);
                Equal(executed, false); Contains(failure!, "Copy"); Equal(owner.OwnedKeys.Count, 1);
            }
            SequenceStroke(owner, binding.Keys[0]); SequenceStroke(owner, binding.Keys[1]); Equal(executed, true);
        });
        if (args.Contains("--extras-desktop")) Check("Native no-repeat requires release before the repeated sequence key", TestNativeSequenceRepeat);
    }

    private static void TestNativeSequenceRepeat()
    {
        using var owner = new HotkeyWindow(); owner.Apply(Configuration.Parse("Ctrl+Shift+Alt+F19+F19=Repeated"));
        var count = 0; owner.Pressed += _ => count++;
        var modifierKeys = new byte[] { 0x11, 0x10, 0x12 };
        var held = modifierKeys.Where(key => (GetAsyncKeyState(key) & 0x8000) != 0).ToHashSet();
        try
        {
            foreach (var key in modifierKeys.Where(key => !held.Contains(key))) keybd_event(key, 0, 0, 0);
            keybd_event(0x82, 0, 0, 0); // F19 down: begins the sequence.
            PumpUntil(() => ((HotkeySequenceMatcher)typeof(HotkeyWindow).GetField("_matcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!).IsPending);
            keybd_event(0x82, 0, 0, 0); // Another down without an up must not complete it.
            for (var i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(10); }
            Equal(count, 0);
            keybd_event(0x82, 0, 2, 0); keybd_event(0x82, 0, 0, 0); PumpUntil(() => count == 1);
        }
        finally
        {
            keybd_event(0x82, 0, 2, 0);
            foreach (var key in modifierKeys.Where(key => !held.Contains(key))) keybd_event(key, 0, 2, 0);
        }
    }
}
