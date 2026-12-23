// Actual unit assertions against production Core functions. No desktop APIs, file writes, action loading,
// native interop, helper processes, test-host packages, or references to the app/integration-test assembly.
using System.Drawing;
using System.Reflection;
using WinOps;

internal static partial class Program
{
    private static int _passed, _failed;
    // These are hypothetical input strings. No file or directory is created or tested for existence.
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.DirectorySeparatorChar.ToString(), "winops-unit-data"));
    private static string P(string name) => Path.Combine(Root, name);

    private static int Main()
    {
        Architecture(); LogDocumentChecks(); ConfigurationEditorChecks(); HotkeySequenceChecks(); SidebarChecks(); RecursiveCopyChecks(); UnboundAndErrorChecks(); ExtrasLogic(); Parsing(); Matching(); History(); Geometry(); Documentation(); EditorPolicy(); Execution();
        Console.WriteLine($"{_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Architecture()
    {
        Test("Core and unit runner have no app, desktop, compiler or process-launch dependencies", () =>
        {
            foreach (var assembly in new[] { typeof(Hotkey).Assembly, typeof(Program).Assembly })
            foreach (var name in assembly.GetReferencedAssemblies().Select(reference => reference.Name!))
                if (name is "WinOps" or "WinOps.Tests" or "WinOps.Extras" or "System.Windows.Forms" or "WindowsBase" or "PresentationCore" or "PresentationFramework" or "System.Diagnostics.Process" or "System.IO.FileSystem.Watcher"
                    || name.StartsWith("UIAutomation", StringComparison.Ordinal) || name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal))
                    throw new Exception("Forbidden unit dependency: " + name);
        });
        Test("Core contains no native-import methods", () =>
        {
            var imports = typeof(Hotkey).Assembly.DefinedTypes.SelectMany(type => type.DeclaredMethods)
                .Where(method => (method.Attributes & MethodAttributes.PinvokeImpl) != 0).ToArray();
            Equal(imports.Length, 0);
        });
    }

    private static void Parsing()
    {
        Test("Equals aliases and whitespace normalize to one key", () =>
        {
            Equal(Hotkey.Parse(" Ctrl + Alt + Equals "), Hotkey.Parse("Control+Alt+Oemplus"));
            Equal(Hotkey.Parse("Ctrl+Alt+="), new Hotkey(3, 0xBB));
        });
        Test("Modifier combinations are order-independent", () => Equal(Hotkey.Parse("Win+Alt+Ctrl+Shift+A"), new Hotkey(15, 'A')));
        foreach (var text in new[] { "Ctrl++", "Ctrl+Ctrl+A", "Hyper+A", "Ctrl+Blah", "A", "Ctrl+F12", "Ctrl+F25", "Ctrl+Alt", "Ctrl+A+B", "CapsLock+C" })
            Test("Reject invalid key " + text, () => Throws<FormatException>(() => Hotkey.Parse(text)));
        foreach (var number in Enumerable.Range(1, 24).Where(number => number != 12))
            Test("Function key F" + number, () => Equal(Hotkey.Parse("Alt+F" + number).VirtualKey, (uint)(0x6F + number)));
        Test("Digits and numeric keypad identities differ", () =>
        {
            Equal(Hotkey.Parse("Ctrl+0").VirtualKey, (uint)'0'); Equal(Hotkey.Parse("Ctrl+Numpad0").VirtualKey, 0x60u);
            Equal(Hotkey.Parse("Ctrl+Numpad9").VirtualKey, 0x69u);
        });
        Test("Lock and system keys remain regular keys", () =>
        {
            Equal(Hotkey.Parse("Ctrl+CapsLock").VirtualKey, 0x14u); Equal(Hotkey.Parse("Alt+NumLock").VirtualKey, 0x90u);
            Equal(Hotkey.Parse("Shift+ScrollLock").VirtualKey, 0x91u); Equal(Hotkey.Parse("Ctrl+PrintScreen").VirtualKey, 0x2Cu);
            Equal(Hotkey.Parse("Alt+Pause").VirtualKey, 0x13u);
        });
        Test("Config trims comments and blank lines", () => Equal(Configuration.Parse("# comment\n; comment\n\n Ctrl+Alt+Equals = Move \n").Single().ActionName, "Move"));
        Test("Config literal equals uses the final separator", () => Equal(Configuration.Parse("Ctrl+Shift+Alt+==Move").Single().Hotkey, Hotkey.Parse("Ctrl+Shift+Alt+Equals")));
        Test("Duplicate keyboard aliases are rejected", () => Throws<FormatException>(() => Configuration.Parse("Ctrl+Alt+Equals=A\nAlt+Control+OemPlus=B"), "Duplicate"));
        Test("Duplicate mouse aliases are rejected", () => Throws<FormatException>(() => Configuration.Parse("HotkeyMouse:Ctrl+Alt+LeftClick=A\nHotkeyMouse:Alt+Control+leftclick=B"), "Duplicate"));
        Test("Config reports every erroneous line", () =>
        {
            var error = Throws<FormatException>(() => Configuration.Parse("Bogus=A\nCtrl+A=../Escape"));
            Contains(error.Message, "(1)"); Contains(error.Message, "(2)");
        });
        Test("Watch paths retain internal equals and normalize without filesystem access", () =>
        {
            var folder = P("A=B"); var file = Path.Combine(folder, "file.txt");
            var bindings = Configuration.Parse($"WatchFolder:{folder}=Folder\nWatchFile:{file}=File");
            Equal(bindings[0].Path, folder); Equal(bindings[1].Path, file);
        });
        Test("All trigger kinds round-trip", () =>
        {
            var text = $"Ctrl+Alt+K=Good\nHotkeyMouse:Ctrl+Shift+K+LeftClick=Good\nWatchFolder:{P("folder")}=Good\nWatchFile:{P("file.txt")}=Good";
            Equal(string.Join('\n', Configuration.Parse(text).Select(binding => binding.ConfigLine)), text);
        });
        Test("Relative watch paths are rejected", () => Throws<FormatException>(() => Configuration.Parse("WatchFile:relative.txt=Good"), "absolute"));
        Test("Watch duplicates may be deferred without disabling key duplicate checks", () =>
        {
            Equal(Configuration.Parse($"WatchFolder:{Root}=A\nWatchFolder:{Root}=B", false).Count, 2);
            Throws<FormatException>(() => Configuration.Parse("Ctrl+A=A\nControl+A=B", false), "Duplicate");
        });
    }

    private static void Matching()
    {
        Test("Mouse match requires exact modifiers, button and declared held key", () =>
        {
            var gesture = MouseGesture.Parse("Ctrl+Alt+K+LeftClick");
            Equal(gesture.Matches(3, "LeftClick", key => key == 'K'), true);
            Equal(gesture.Matches(7, "LeftClick", _ => true), false);
            Equal(gesture.Matches(3, "RightClick", _ => true), false);
            Equal(gesture.Matches(3, "LeftClick", _ => false), false);
            Equal(MouseGesture.Parse("Ctrl+Alt+LeftClick").Matches(3, "LeftClick", _ => false), true);
        });
        Test("Mouse parse rejects invalid buttons", () => Throws<FormatException>(() => MouseGesture.Parse("Ctrl+Banana")));
        Test("Keyboard conflicts normalize aliases", () =>
        {
            var a = B("Ctrl+Alt+Equals=A"); var b = B("Alt+Control+OemPlus=B"); Equal(BindingConflicts.Overlap(a, b), true);
            Equal(BindingConflicts.Overlap(a, B("Ctrl+Alt+Minus=C")), false);
        });
        Test("Held-key keyboard/mouse overlap is symmetric", () =>
        {
            var key = B("Ctrl+Alt+K=A"); var mouse = B("HotkeyMouse:Ctrl+Alt+K+LeftClick=B");
            Equal(BindingConflicts.Overlap(key, mouse), true); Equal(BindingConflicts.Overlap(mouse, key), true);
            Equal(BindingConflicts.Overlap(key, B("HotkeyMouse:Ctrl+Alt+J+LeftClick=C")), false);
        });
        Test("Modifier-only mouse binding overlaps held-key variants of the same button", () =>
        {
            var wildcard = B("HotkeyMouse:Ctrl+Alt+LeftClick=A"); var held = B("HotkeyMouse:Ctrl+Alt+K+LeftClick=B");
            Equal(BindingConflicts.Overlap(wildcard, held), true); Equal(BindingConflicts.Overlap(held, wildcard), true);
            Equal(BindingConflicts.Overlap(wildcard, B("HotkeyMouse:Ctrl+Alt+RightClick=C")), false);
        });
        Test("Watch and keyboard bindings do not structurally collide", () => Equal(BindingConflicts.Overlap(B($"WatchFile:{P("x")}=A"), B("Ctrl+A=B")), false));
        Test("Common shortcut risks are data, not Windows registration probes", () =>
        {
            Equal(CommonShortcuts.Find(Hotkey.Parse("Ctrl+C")), "Copy");
            Contains(CommonShortcuts.Find(Hotkey.Parse("Ctrl+Equals"))!, "Zoom in");
            Equal(CommonShortcuts.Find(Hotkey.Parse("Ctrl+Alt+Shift+F8")), null);
        });
        Test("Advertised shortcut aliases and alternatives match", () =>
        {
            Equal(ShortcutText.MatchesBinding("Control+PgUp", B("Ctrl+PageUp=A")), true);
            Equal(ShortcutText.MatchesBinding("Ctrl+Q; Ctrl+PgUp", B("Ctrl+PageUp=A")), true);
            Equal(ShortcutText.MatchesBinding("Ctrl+PgDn", B("Ctrl+PageUp=A")), false);
            Equal(ShortcutText.MatchesBinding("Ctrl+K,Ctrl+C", B("Ctrl+C=A")), false);
        });
        Test("Advertised text matches held keyboard prefixes and full mouse gestures", () =>
        {
            Equal(ShortcutText.MatchesBinding("Ctrl+K", B("HotkeyMouse:Ctrl+K+LeftClick=A")), true);
            Equal(ShortcutText.MatchesBinding("Ctrl+Alt+LeftClick", B("HotkeyMouse:Alt+Control+LeftClick=A")), true);
            Equal(ShortcutText.MatchesBinding("Ctrl+Alt+RightClick", B("HotkeyMouse:Ctrl+Alt+LeftClick=A")), false);
        });
    }

    private static void History()
    {
        Test("MRU keeps ten newest unique paths", () =>
        {
            string[] values = [];
            for (var i = 0; i < 12; i++) values = RecentPathHistory.Add(values, P("file" + i));
            Equal(values.Length, 10); Equal(values[0], P("file11")); Equal(values[^1], P("file2"));
        });
        Test("MRU promotes a case-insensitive duplicate without mutating input", () =>
        {
            var input = new[] { P("first"), P("second") }; var before = string.Join('|', input);
            var promoted = RecentPathHistory.Add(input, P("second").ToUpperInvariant());
            Equal(promoted.Length, 2); Equal(promoted[0], P("second").ToUpperInvariant()); Equal(string.Join('|', input), before);
        });
        Test("MRU removal is case-insensitive and leaves input unchanged", () =>
        {
            var input = new[] { P("first"), P("second") };
            Equal(RecentPathHistory.Remove(input, P("first").ToUpperInvariant()).Single(), P("second")); Equal(input.Length, 2);
        });
        Test("MRU cleans null, relative, blank and duplicate stored values", () =>
        {
            var values = RecentPathHistory.Clean(new[] { null, "", "relative", P("a"), P("a").ToUpperInvariant(), P("b") });
            Equal(string.Join('|', values), P("a") + "|" + P("b")); Equal(RecentPathHistory.Clean(null).Length, 0);
        });
        Test("Separate history inputs do not share state", () =>
        {
            var files = RecentPathHistory.Add([], P("file.txt")); var folders = RecentPathHistory.Add([], P("folder"));
            Equal(files.Single(), P("file.txt")); Equal(folders.Single(), P("folder"));
        });
    }

    private static void Geometry()
    {
        Test("Monitor mapping preserves relative position, negative origins and DPI", () => Equal(
            WindowGeometry.MapToMonitor(new(480, 270, 960, 540), new(0, 0, 1920, 1080), new(-2560, -200, 2560, 1440), 1.5), new Rectangle(-2000, 115, 1440, 810)));
        Test("Monitor mapping clamps oversized/offscreen windows", () => Equal(
            WindowGeometry.MapToMonitor(new(-500, -500, 4000, 3000), new(0, 0, 1920, 1080), new(1920, 0, 1280, 720), 1), new Rectangle(1920, 0, 1280, 720)));
        Test("Editor geometry centers and clamps on negative-origin monitors", () => Equal(
            WindowGeometry.FitInWorkArea(new(0, 0, 2000, 900), new(-1280, -100, 1280, 720)), new Rectangle(-1280, -100, 1280, 720)));
        Test("Editor geometry centers a smaller rectangle", () => Equal(
            WindowGeometry.FitInWorkArea(new(8000, 9000, 600, 400), new(0, 0, 1920, 1080)), new Rectangle(660, 340, 600, 400)));
        Test("Flyout bottom aligns with owner while preserving opening side", () => Equal(
            WindowGeometry.BottomAlignedFlyout(new(1000, 750, 200, 100), new(800, 600, 200, 250), new(0, 0, 1920, 1080)), new Rectangle(1000, 750, 200, 100)));
        Test("Flyout alignment corrects Windows top-aligned placement", () => Equal(
            WindowGeometry.BottomAlignedFlyout(new(1000, 820, 200, 100), new(800, 600, 200, 250), new(0, 0, 1920, 1080)), new Rectangle(1000, 750, 200, 100)));
        Test("Flyout clamps on negative-origin monitors and below taskbars", () => Equal(
            WindowGeometry.BottomAlignedFlyout(new(-1400, 0, 200, 100), new(-1200, 600, 200, 250), new(-1280, -100, 1280, 720)), new Rectangle(-1280, 520, 200, 100)));
        Test("Oversized flyout stays at work area origin", () => Equal(
            WindowGeometry.BottomAlignedFlyout(new(200, 400, 2000, 1500), new(20, 20, 200, 200), new(0, 0, 1280, 720)), new Rectangle(0, 0, 2000, 1500)));

    }

    private static void Documentation()
    {
        Test("Documentation renders all trigger kinds, descriptions and source settings", () =>
        {
            var bindings = Configuration.Parse($"Ctrl+Alt+Equals=Alpha\nHotkeyMouse:Ctrl+LeftClick=Alpha\nWatchFolder:{Root}=Zebra\nWatchFile:{P("data.txt")}=Zebra");
            var metadata = new[] { new ActionMetadata("Zebra", "Folder report", ActionCategory.FileSystem, ActionInputKind.FolderOrFile, new(Root, TimeSpan.FromSeconds(90))),
                new ActionMetadata("Alpha", "Window action", ActionCategory.Window, ActionInputKind.None), new ActionMetadata("Unbound", "Spare", ActionCategory.Common, ActionInputKind.None) };
            var doc = ActionDocumentationRenderer.Render(metadata, bindings);
            Contains(doc, "`Ctrl+Alt+Equals`"); Contains(doc, "Hotkey + mouse"); Contains(doc, "Folder to watch"); Contains(doc, "File to watch");
            Contains(doc, "Folder report"); Contains(doc, "Folder or file"); Contains(doc, "00:01:30"); Contains(doc, "`Unbound` | Unbound");
            if (doc.IndexOf("| `Alpha`", StringComparison.Ordinal) >= doc.IndexOf("| `Zebra`", StringComparison.Ordinal)) throw new Exception("Catalog was not sorted.");
        });
        Test("Documentation distinguishes immediate watches", () => Contains(ActionDocumentationRenderer.Render(
            new[] { new ActionMetadata("Watch", "Example", ActionCategory.FileSystem, ActionInputKind.File, new(Root, TimeSpan.Zero)) }, []), "Immediate change events"));
    }

    private static void EditorPolicy()
    {
        Test("Registered Markdown association skips all application lookups", () =>
        {
            var doc = P("readme.MD"); var result = FileOpenPolicy.Resolve(doc, false, _ => throw new Exception("Unexpected lookup"), _ => true);
            Equal(result, new FileOpenPlan(doc, null, true));
        });
        Test("Directory policy skips file associations and application lookups", () => Equal(FileOpenPolicy.Resolve(Root, true,
            _ => throw new Exception("Unexpected lookup"), _ => throw new Exception("Unexpected association")), new FileOpenPlan(Root, null, true)));
        Test("Markdown fallback prefers MarkText", () => Equal(FileOpenPolicy.Resolve(P("x.md"), false, name => P(name), _ => false), new FileOpenPlan(P("MarkText.exe"), P("x.md"), false)));
        Test("Text policy prefers Notepad++", () => Equal(FileOpenPolicy.Resolve(P("x.cs"), false, name => P(name), _ => false).Program, P("notepad++.exe")));
        Test("Missing editor policy falls back to Notepad", () => Equal(FileOpenPolicy.Resolve(P("x.md"), false, _ => null, _ => false).Program, "notepad.exe"));
        Test("Editor-family predicate handles names and platform-native paths", () =>
        {
            Equal(FileOpenPolicy.IsEditor("Notepad.exe"), true); Equal(FileOpenPolicy.IsEditor(P("notepad++.exe")), true); Equal(FileOpenPolicy.IsEditor("MarkText.exe"), false);
        });
        Test("Broken Markdown association retries MarkText with the original path", () =>
        {
            var calls = new List<FileOpenPlan>(); var warnings = new List<string>(); var failure = new Exception("Removed handler");
            FileOpenPolicy.Open(P("guide.md"), false, name => P(name), _ => true,
                plan => { calls.Add(plan); if (plan.UseShell) throw failure; }, ex => ex == failure, warnings.Add);
            Equal(calls.Count, 2); Equal(calls[0], new FileOpenPlan(P("guide.md"), null, true));
            Equal(calls[1], new FileOpenPlan(P("MarkText.exe"), P("guide.md"), false)); Equal(warnings.Count, 1);
        });
        Test("Broken Markdown association falls back to Notepad++ then Notepad", () =>
        {
            foreach (var installed in new[] { true, false })
            {
                var calls = new List<FileOpenPlan>();
                FileOpenPolicy.Open(P("guide.MD"), false, name => installed && name == "notepad++.exe" ? P(name) : null, _ => true,
                    plan => { calls.Add(plan); if (plan.UseShell) throw new Exception(); }, _ => true);
                Equal(calls.Count, 2); Equal(calls[1].Program, installed ? P("notepad++.exe") : "notepad.exe");
            }
        });
        Test("Working Markdown association launches once without editor lookup", () =>
        {
            var calls = 0;
            FileOpenPolicy.Open(P("guide.md"), false, _ => throw new Exception("Unexpected lookup"), _ => true, _ => calls++, _ => true);
            Equal(calls, 1);
        });
        Test("Access denied does not trigger an editor fallback", () =>
        {
            var calls = 0;
            Throws<UnauthorizedAccessException>(() => FileOpenPolicy.Open(P("guide.md"), false, _ => throw new Exception("Unexpected lookup"), _ => true,
                _ => { calls++; throw new UnauthorizedAccessException(); }, _ => false));
            Equal(calls, 1);
        });
        Test("Folder and non-Markdown launch failures are never retried", () =>
        {
            foreach (var folder in new[] { true, false })
            {
                var calls = 0;
                Throws<InvalidOperationException>(() => FileOpenPolicy.Open(P(folder ? "directory.md" : "file.cs"), folder, _ => null, _ => true,
                    _ => { calls++; throw new InvalidOperationException(); }, _ => true));
                Equal(calls, 1);
            }
        });
        Test("Fallback failure propagates without an infinite retry", () =>
        {
            var calls = 0;
            Throws<InvalidOperationException>(() => FileOpenPolicy.Open(P("guide.md"), false, _ => null, _ => true,
                _ => { calls++; throw new InvalidOperationException(); }, _ => true));
            Equal(calls, 2);
        });
        Test("Association error classification includes the observed COM error but excludes access denial", () =>
        {
            foreach (var code in new[] { 2, 3, 1155, unchecked((int)0x800401F5), unchecked((int)0x80040154) }) Equal(FileOpenPolicy.IsUnavailableAssociation(code), true);
            Equal(FileOpenPolicy.IsUnavailableAssociation(5), false); Equal(FileOpenPolicy.IsUnavailableAssociation(0), false);
        });

    }

    private static void Execution()
    {
        Test("Execution gate invalidates work across stop/resume", () =>
        {
            var gate = new ExecutionGate(); var original = gate.Epoch; Equal(gate.Allows(original), true);
            gate.SetEnabled(false); var stopped = gate.Epoch; Equal(gate.Allows(original), false); Equal(gate.Allows(stopped), false);
            gate.SetEnabled(true); Equal(gate.Allows(original), false); Equal(gate.Allows(stopped), false); Equal(gate.Allows(gate.Epoch), true);
        });
        Test("Every gate transition changes the epoch", () =>
        {
            var gate = new ExecutionGate(); var before = gate.Epoch; gate.SetEnabled(true); Equal(gate.Allows(before), false);
        });
    }

    private static Binding B(string text) => Configuration.Parse(text).Single();
    private static void Test(string name, Action assertion)
    {
        try { assertion(); _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
    }
    private static void Equal<T>(T actual, T expected)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new Exception($"Expected {expected}; got {actual}.");
    }
    private static void Contains(string value, string expected)
    {
        if (!value.Contains(expected, StringComparison.Ordinal)) throw new Exception($"Missing '{expected}'.");
    }
    private static T Throws<T>(Action assertion, string? message = null) where T : Exception
    {
        try { assertion(); } catch (T ex) { if (message != null) Contains(ex.Message, message); return ex; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}
