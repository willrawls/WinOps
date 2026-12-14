// Selects the registered Markdown handler or preferred text editor, then launches it with structured arguments.
// Only Notepad-family windows receive mouse-monitor placement.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace WinOps;

public sealed record FileOpenPlan(string Program, string? Argument, bool UseShell);

public static class FileOpener
{
    // Keep editor selection pure and injectable so preference behavior can be checked without opening user files.
    public static FileOpenPlan Resolve(string path, bool directory, Func<string, string?> findApplication, Func<string, bool> hasAssociation)
    {
        if (directory) return new(path, null, true);
        if (Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
        {
            if (hasAssociation(".md")) return new(path, null, true);
            var markdown = findApplication("MarkText.exe");
            if (markdown != null) return new(markdown, path, false);
        }
        return new(findApplication("notepad++.exe") ?? "notepad.exe", path, false);
    }

    // Capture the mouse monitor before launching: it may move while the editor initializes.
    public static void Open(string path, Action<string>? warning = null)
    {
        var plan = Resolve(path, Directory.Exists(path), FindApplication, HasAssociation);
        var target = Screen.FromPoint(Cursor.Position).WorkingArea;
        var program = plan.UseShell ? AssociatedProgram(Path.GetExtension(path)) : plan.Program;
        var placeEditor = !Directory.Exists(path) && program != null && EditorPlacement.IsEditor(program);
        var before = placeEditor ? EditorPlacement.Windows() : null;
        var info = new ProcessStartInfo(plan.Program) { UseShellExecute = plan.UseShell };
        if (plan.Argument != null) info.ArgumentList.Add(plan.Argument);
        using var process = Process.Start(info);
        if (before != null) _ = EditorPlacement.FollowOpen(path, target, before, warning);
    }

    // Honor Windows App Paths, then PATH and common installation directories; do not assume Notepad++ is installed.
    public static string? FindApplication(string executable)
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + executable);
                var path = (key?.GetValue(null) as string)?.Trim('"');
                if (path != null && File.Exists(path)) return path;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Concat(new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Notepad++"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Notepad++"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Notepad++"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MarkText"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MarkText")
            });
        foreach (var folder in folders.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            try { var path = Path.Combine(folder.Trim('"'), executable); if (File.Exists(path)) return path; }
            catch (ArgumentException) { }
        }
        return null;
    }

    private static bool HasAssociation(string extension)
    {
        var text = new StringBuilder(32768);
        uint length = (uint)text.Capacity;
        return AssocQueryString(0, 1, extension, "open", text, ref length) == 0 && text.Length != 0;
    }

    private static string? AssociatedProgram(string extension)
    {
        var text = new StringBuilder(32768);
        uint length = (uint)text.Capacity;
        return AssocQueryString(0, 2, extension, "open", text, ref length) == 0 ? text.ToString() : null;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(uint flags, uint type, string association, string extra, StringBuilder output, ref uint length);
}
