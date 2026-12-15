// Uses dedicated windows/editor instances; never closes arbitrary user editor windows.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using WinOps;

internal static partial class Program
{
    private static int ShortcutHost(string marker)
    {
        using var form = new Form { Text = "WinOps advertised shortcut test", ShowInTaskbar = false };
        var menu = CreateMenu();
        AppendMenu(menu, 0, 101, "&Actual custom command\tCtrl+C");
        form.Shown += (_, _) => { SetMenu(form.Handle, menu); File.WriteAllText(marker, form.Handle.ToString()); };
        try { Application.Run(form); }
        finally { DestroyMenu(menu); }
        return 0;
    }

    private static void EditorAndShortcutChecks(string[] args)
    {
        Check("Shell association failures accept native codes and COM HRESULTs but never permission errors", () =>
        {
            Equal(FileOpener.IsUnavailableAssociation(new System.ComponentModel.Win32Exception(1155, "missing")), true);
            Equal(FileOpener.IsUnavailableAssociation(new AssociationFailure()), true);
            Equal(FileOpener.IsUnavailableAssociation(new System.ComponentModel.Win32Exception(5, "access denied")), false);
            Equal(FileOpener.IsUnavailableAssociation(new UnauthorizedAccessException()), false);
        });
        Check("Actual cross-process menu shortcuts are detected for keyboard and mouse without guesses", () =>
        {
            var root = Fixture("observed-shortcuts");
            var marker = Path.Combine(root, "window.txt");
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            info.ArgumentList.Add("--shortcut-host"); info.ArgumentList.Add(marker);
            using var host = Process.Start(info)!;
            try
            {
                PumpUntil(() => File.Exists(marker));
                Contains(ObservedShortcuts.Find(Hotkey.Parse("Ctrl+C")) ?? "", "Ctrl+C");
                var key = KeyAvailability.Check(root, Configuration.Parse("Ctrl+C=Candidate").Single());
                Equal(key.Available, false); Contains(key.Message, "running application");
                Equal(KeyAvailability.Check(root, Configuration.Parse("HotkeyMouse:Ctrl+C+LeftClick=Candidate").Single()).Available, false);
                var window = nint.Parse(File.ReadAllText(marker));
                var menu = GetMenuForTest(window);
                // A different advertised shortcut is not treated as a conflict.
                Equal(ObservedShortcuts.FindInMenu(menu, Hotkey.Parse("Ctrl+Q")), null);
                Contains(ObservedShortcuts.FindInMenu(menu, Hotkey.Parse("Ctrl+C")) ?? "", "Actual custom command");
            }
            finally
            {
                host.CloseMainWindow();
                if (!host.WaitForExit(5000)) { host.Kill(); host.WaitForExit(); }
            }
        });
        if (args.Contains("--desktop")) Check("Editor placement moves normal and maximized windows to the requested monitor", () =>
        {
            var screens = Screen.AllScreens;
            using var form = new Form { Text = "WinOps editor placement test", StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(screens[0].WorkingArea.Left + 100, screens[0].WorkingArea.Top + 100, 600, 400) };
            form.Show(); Application.DoEvents();
            var target = screens[^1];
            EditorPlacement.Move(form.Handle, target.WorkingArea); Application.DoEvents();
            Equal(Screen.FromHandle(form.Handle).DeviceName, target.DeviceName);
            form.WindowState = FormWindowState.Maximized; Application.DoEvents();
            target = screens[0];
            EditorPlacement.Move(form.Handle, target.WorkingArea); Application.DoEvents();
            Equal(Screen.FromHandle(form.Handle).DeviceName, target.DeviceName);
            Equal(form.WindowState, FormWindowState.Maximized);
        });
        if (args.Contains("--editor-live")) Check("A real Notepad++ window is detected and placed, including reuse", () =>
        {
            var editor = FileOpener.FindApplication("notepad++.exe") ?? throw new Exception("Notepad++ unavailable");
            var path = Path.Combine(Temp, "WinOps-placement-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(path, "WinOps editor placement verification");
            var before = EditorPlacement.Windows();
            var info = new ProcessStartInfo(editor) { UseShellExecute = false };
            foreach (var argument in new[] { "-multiInst", "-nosession", path }) info.ArgumentList.Add(argument);
            using var process = Process.Start(info)!;
            try
            {
                var target = Screen.AllScreens[^1];
                var warnings = new List<string>();
                var placement = EditorPlacement.FollowOpen(path, target.WorkingArea, before, warnings.Add);
                PumpUntil(() => placement.IsCompleted); placement.GetAwaiter().GetResult();
                Equal(warnings.Count, 0);
                var window = EditorPlacement.Windows().Single(w => w.Value.Contains(Path.GetFileName(path))).Key;
                Equal(Screen.FromHandle(window).DeviceName, target.DeviceName);
                var usage = ObservedShortcuts.FindInMenu(GetMenuForTest(window), Hotkey.Parse("Ctrl+C"));
                Contains(usage ?? "", "Ctrl+C");
                before = EditorPlacement.Windows();
                target = Screen.AllScreens[0];
                placement = EditorPlacement.FollowOpen(path, target.WorkingArea, before, warnings.Add);
                PumpUntil(() => placement.IsCompleted); placement.GetAwaiter().GetResult();
                Equal(warnings.Count, 0); Equal(Screen.FromHandle(window).DeviceName, target.DeviceName);
            }
            finally
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(5000)) throw new Exception("The dedicated Notepad++ test instance did not close; existing editors were left untouched.");
            }
        });
    }

    // Some shell failures expose the useful COM code only through HResult.
    private sealed class AssociationFailure : System.ComponentModel.Win32Exception
    {
        public AssociationFailure() : base(0, "missing COM handler") { HResult = unchecked((int)0x800401F5); }
    }

    [DllImport("user32.dll")] private static extern nint CreateMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string text);
    [DllImport("user32.dll")] private static extern bool SetMenu(nint window, nint menu);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll", EntryPoint = "GetMenu")] private static extern nint GetMenuForTest(nint window);
}
