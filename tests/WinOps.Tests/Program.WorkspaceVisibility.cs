// Windows CI only. A separate hidden-launch process reproduces the installer's STARTUPINFO state.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using WinOps;

internal static partial class Program
{
    private static int HiddenWorkspaceHost(string marker)
    {
        try
        {
            using var window = new WorkspaceWindow(Path.GetDirectoryName(marker)!, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { });
            window.Show(); window.Activate(); Application.DoEvents();
            var initiallySuppressed = !window.NativeVisible;
            window.OpenWorkspace(); Application.DoEvents();
            var first = window.NativeVisible;
            HideWorkspaceForTest(window.Handle, 0); // Hide natively without trusting the managed Visible flag.
            window.OpenWorkspace(); Application.DoEvents(); var reopened = window.NativeVisible;
            window.WindowState = FormWindowState.Minimized; Application.DoEvents();
            window.OpenWorkspace(); Application.DoEvents();
            var restored = window.NativeVisible && window.WindowState == FormWindowState.Normal;
            window.Bounds = new System.Drawing.Rectangle(100000, 100000, 900, 600);
            window.OpenWorkspace(); Application.DoEvents();
            var onScreen = Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(window.Bounds));
            File.WriteAllText(marker, JsonSerializer.Serialize(new { InitiallySuppressed = initiallySuppressed, First = first, Reopened = reopened, Restored = restored, OnScreen = onScreen }));
            window.Shutdown(); return first && reopened && restored && onScreen ? 0 : 1;
        }
        catch (Exception ex) { File.WriteAllText(marker, ex.ToString()); return 1; }
    }

    private static void TestHiddenWorkspaceLaunch()
    {
        var root = Fixture("hidden-workspace"); var marker = Path.Combine(root, "result.json");
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        info.ArgumentList.Add("--workspace-hidden-host"); info.ArgumentList.Add(marker);
        using var child = Process.Start(info)!;
        try
        {
            PumpUntil(() => child.HasExited);
            if (!File.Exists(marker)) throw new Exception("Hidden workspace helper did not report visibility.");
            var result = File.ReadAllText(marker);
            if (child.ExitCode != 0) throw new Exception(result);
            using var document = JsonDocument.Parse(result);
            Console.WriteLine("Hidden launch suppressed the initial managed Show: " + document.RootElement.GetProperty("InitiallySuppressed").GetBoolean());
            foreach (var name in new[] { "First", "Reopened", "Restored", "OnScreen" }) Equal(document.RootElement.GetProperty(name).GetBoolean(), true);
        }
        finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } }
    }

    [DllImport("user32.dll", EntryPoint = "ShowWindow")] private static extern bool HideWorkspaceForTest(nint window, int command);
}
