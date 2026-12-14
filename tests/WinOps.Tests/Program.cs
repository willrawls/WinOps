// Runs independent contract/configuration scenarios and reports the final pass/fail count.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using WinOps;
using Binding = WinOps.Binding;

internal static partial class Program
{
    private static int _passed;
    private static int _failed;
    private static readonly string Temp = Path.Combine(Path.GetTempPath(), "WinOps.Tests." + Guid.NewGuid().ToString("N"));

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if (args.Contains("--shortcut-host")) return ShortcutHost(args[^1]);
        if (args.Contains("--uia-host")) return AutomationHost(args[^1]);
        Directory.CreateDirectory(Temp);
        try
        {
            Check("Equals aliases normalize", () => Equal(Hotkey.Parse(" Ctrl + Alt + Equals "), Hotkey.Parse("Control+Alt+Oemplus")));
            Check("Valid keys", () => { foreach (var key in new[] { "Ctrl+A", "Win+Shift+Left", "Alt+F24", "Ctrl+Numpad0", "Alt+0" }) Hotkey.Parse(key); });
            foreach (var text in new[] { "Ctrl++", "Ctrl+Ctrl+A", "Hyper+A", "Ctrl+Blah", "A", "Ctrl+F12", "Ctrl+F25", "Ctrl+Alt", "Ctrl+A+B" })
                Check($"Reject {text}", () => Throws(() => Hotkey.Parse(text)));
            Check("Config trims whitespace and comments", () => Equal(Configuration.Parse("# example\n\n Ctrl+Alt+Equals = MoveToOtherMonitor \n").Single().ActionName, "MoveToOtherMonitor"));
            Check("Duplicate aliases rejected", () => Throws(() => Configuration.Parse("Ctrl+Alt+Equals=A\nAlt+Control+OemPlus=B"), "Duplicate"));
            Check("Literal equals key and default modifiers", () => Equal(Configuration.Parse("Ctrl+Shift+Alt+==MoveToOtherMonitor").Single().Hotkey, Hotkey.Parse("Ctrl+Shift+Alt+Equals")));
            Check("Config collects errors with line numbers", () =>
            {
                var ex = Throws(() => Configuration.Parse("Bogus=A\nCtrl+A=../Escape"));
                Contains(ex.Message, "(1)"); Contains(ex.Message, "(2)");
            });
            Check("Missing config rejected", () => Throws(() => PreparedReload.Prepare(Temp, new Dictionary<string, CompiledAction>())));
            Check("Shipped action compiles dynamically", () =>
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Actions", "MoveToOtherMonitor.cs");
                using var compiled = new ActionCompiler().Compile(path, File.ReadAllText(path, Encoding.UTF8));
            });
            foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Templates"), "*.cs"))
                Check($"Template {Path.GetFileName(path)} compiles", () =>
                {
                    using var compiled = new ActionCompiler().Compile(path, File.ReadAllText(path, Encoding.UTF8));
                });
            Check("Action documentation lists current trigger bindings", () =>
            {
                var doc = ActionDocumentation.Render(["MoveToOtherMonitor", "UnboundAction"], Configuration.Parse("Ctrl+Shift+Alt+Equals=MoveToOtherMonitor"));
                Contains(doc, "`Ctrl+Shift+Alt+Equals`"); Contains(doc, "Hotkey + mouse"); Contains(doc, "Folder to watch"); Contains(doc, "File to watch"); Contains(doc, "`UnboundAction` | Unbound");
                ActionDocumentation.Write(Temp, ["MoveToOtherMonitor"], Configuration.Parse("Ctrl+A=MoveToOtherMonitor"));
                Contains(File.ReadAllText(Path.Combine(Temp, "Actions.md"), Encoding.UTF8), "`Ctrl+A`");
            });
            Check("Compiler errors contain filename and line", () =>
            {
                var ex = Throws(() => new ActionCompiler().Compile("Broken.cs", "public class Broken { invalid c# syntax; }"));
                Contains(ex.Message, "Broken.cs(1,"); Contains(ex.Message, "error CS");
            });
            Check("Missing action contract rejected", () => Throws(() => new ActionCompiler().Compile("TestAction.cs", "public class TestAction {}"), "IWinOpsAction"));
            Check("Wrong action class name rejected", () => Throws(() => new ActionCompiler().Compile("Other.cs", Source("TestAction", "")), "Other"));
            Check("Action execution and exceptions are contained", () => TestRunner().GetAwaiter().GetResult());
            Check("Transactional reload preserves old actions on errors", TestReload);
            Check("Monitor mapping supports negative origins and DPI", () =>
            {
                var result = MoveToOtherMonitor.MapRectangle(new Rectangle(480, 270, 960, 540), new Rectangle(0, 0, 1920, 1080), new Rectangle(-2560, -200, 2560, 1440), 1.5);
                Equal(result, new Rectangle(-2000, 115, 1440, 810));
            });
            Check("Oversized/offscreen window is clamped", () =>
                Equal(MoveToOtherMonitor.MapRectangle(new Rectangle(-500, -500, 4000, 3000), new Rectangle(0, 0, 1920, 1080), new Rectangle(1920, 0, 1280, 720), 1), new Rectangle(1920, 0, 1280, 720)));
            Check("Actual global hotkey conflict and rollback", TestRegistration);
            AutomationChecks();
            KeyboardChecks(args);
            HistoryChecks(args);
            ExtendedChecks(args);
            ActionChecks(args);
            DisabledChecks(args);
            WatchTemplateChecks();
            EditorAndShortcutChecks(args);
            if (args.Contains("--desktop")) Check("Move real test window; preserve maximized state", TestDesktop);
        }
        finally
        {
            // Only delete this test's unique temporary directory.
            Directory.Delete(Temp, true);
        }
        Console.WriteLine($"{_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static string Source(string name, string body) => $"using WinOps; public sealed class {name} : IWinOpsAction {{ public string Description => \"Test action {name}\"; public void Execute(ActionContext c) {{ {body} }} }}";

    private static async Task TestRunner()
    {
        var log = new LogFile(Temp);
        var notifications = new List<string>();
        var runner = new ActionRunner(log, notifications.Add);
        using var good = new ActionCompiler().Compile("Good.cs", Source("Good", "c.Log(\"worked\"); c.Warning(\"explicit warning\");"));
        using var bad = new ActionCompiler().Compile("Bad.cs", Source("Bad", "throw new System.InvalidOperationException(\"intentional test\");"));
        using var slow = new ActionCompiler().Compile("Slow.cs", Source("Slow", "System.Threading.Thread.Sleep(250);"));
        Equal(await runner.RunAsync("Bad", bad, 0), false);
        Equal(notifications.Count, 1);
        Equal(await runner.RunAsync("Good", good, 0), true);
        var task = runner.RunAsync("Slow", slow, 0);
        Equal(await runner.RunAsync("Good", good, 0), false);
        Equal(await task, true);
        Contains(File.ReadAllText(log.Path, Encoding.UTF8), "intentional test");
        var text = File.ReadAllText(log.Path, Encoding.UTF8);
        Contains(text, "explicit warning");
        if (text.Contains("worked") || text.Contains("Executed '")) throw new Exception("Informational action output reached the log.");
    }

    private static void TestReload()
    {
        var root = Path.Combine(Temp, "reload");
        Directory.CreateDirectory(Path.Combine(root, "Actions"));
        var file = Path.Combine(root, "Actions", "Reloadable.cs");
        var config = Path.Combine(root, "WinOps.config");
        File.WriteAllText(config, "Ctrl+Alt+Equals=Reloadable", Encoding.UTF8);
        File.WriteAllText(file, Source("Reloadable", "c.Log(\"v1\");"), Encoding.UTF8);
        var current = new Dictionary<string, CompiledAction>();
        using (var initial = PreparedReload.Prepare(root, current)) { initial.Commit(current); current = initial.Actions; }
        var old = current["Reloadable"];
        using (var unchanged = PreparedReload.Prepare(root, current)) Equal(unchanged.ChangedCount, 0);
        File.WriteAllText(file, "broken", Encoding.UTF8);
        Throws(() => PreparedReload.Prepare(root, current), "error CS");
        var output = new List<string>();
        old.Execute(new ActionContext(0, output.Add)); Equal(output.Last(), "v1");
        File.WriteAllText(file, Source("Reloadable", "c.Log(\"v2\");"), Encoding.UTF8);
        using (var next = PreparedReload.Prepare(root, current)) { Equal(next.ChangedCount, 1); next.Commit(current); current = next.Actions; }
        current["Reloadable"].Execute(new ActionContext(0, output.Add)); Equal(output.Last(), "v2");
        File.Delete(file);
        Throws(() => PreparedReload.Prepare(root, current), "missing");
        current["Reloadable"].Execute(new ActionContext(0, output.Add)); Equal(output.Last(), "v2");
        File.WriteAllText(config, "Ctrl+A=Missing", Encoding.UTF8);
        Throws(() => PreparedReload.Prepare(root, current), "Missing");
        foreach (var action in current.Values) action.Dispose();
    }

    private static void TestRegistration()
    {
        using var owner = new HotkeyWindow();
        using var other = new HotkeyWindow();
        var occupied = new Binding(Hotkey.Parse("Ctrl+Alt+Shift+F9"), "Ctrl+Alt+Shift+F9", "A");
        var free = new Binding(Hotkey.Parse("Ctrl+Alt+Shift+F10"), "Ctrl+Alt+Shift+F10", "B");
        owner.Apply([occupied]);
        Throws(() => other.Apply([free, occupied]), "Cannot register");
        Equal(other.Count, 0);
        owner.Apply([occupied, free]); // Proves failed batch released its successful registration.
        Equal(owner.Count, 2);
        Throws(() => other.Apply([occupied]));
        Equal(owner.Count, 2);
        owner.Apply([]);
        other.Apply([occupied]);
        Equal(other.Count, 1);
    }

    private static void TestDesktop()
    {
        var screens = Screen.AllScreens;
        Console.WriteLine($"Desktop: {screens.Length} monitor(s): {string.Join(", ", screens.Select(s => $"{s.DeviceName} {s.Bounds}"))}");
        using var form = new Form { Text = "WinOps movement verification", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(screens[0].WorkingArea.Left + 100, screens[0].WorkingArea.Top + 100, 600, 400) };
        form.Show(); Application.DoEvents();
        var context = new ActionContext(form.Handle, Console.WriteLine);
        var source = Screen.FromHandle(form.Handle);
        // Execute on this UI thread so the test window processes its own messages synchronously.
        new MoveToOtherMonitor().Execute(context);
        Application.DoEvents();
        if (screens.Length > 1 && Screen.FromHandle(form.Handle).DeviceName == source.DeviceName) throw new Exception("Window did not change monitors.");
        form.WindowState = FormWindowState.Maximized;
        Application.DoEvents();
        source = Screen.FromHandle(form.Handle);
        new MoveToOtherMonitor().Execute(context);
        Application.DoEvents();
        Equal(form.WindowState, FormWindowState.Maximized);
        if (screens.Length > 1 && Screen.FromHandle(form.Handle).DeviceName == source.DeviceName) throw new Exception("Maximized window did not change monitors.");
        form.Close();
    }

    private static void Check(string name, Action test)
    {
        try { test(); _passed++; Console.WriteLine($"PASS {name}"); }
        catch (Exception ex) { _failed++; Console.WriteLine($"FAIL {name}\n{ex}"); }
    }
    private static Exception Throws(Action action, string? expected = null)
    {
        try { action(); }
        catch (Exception ex) { if (expected != null) Contains(ex.Message, expected); return ex; }
        throw new Exception("Expected an exception.");
    }
    private static void Contains(string value, string expected)
    {
        if (!value.Contains(expected, StringComparison.OrdinalIgnoreCase)) throw new Exception($"Expected '{expected}' in '{value}'.");
    }
    private static void Equal<T>(T actual, T expected)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new Exception($"Expected {expected}; got {actual}.");
    }
}
