// Selects the registered Markdown handler or preferred text editor, then launches it with structured arguments.
// Only Notepad-family windows receive mouse-monitor placement.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace WinOps;

public static class FileOpener
{
    // Keep editor selection pure and injectable so preference behavior can be checked without opening user files.
    public static FileOpenPlan Resolve(string path, bool directory, Func<string, string?> findApplication, Func<string, bool> hasAssociation)
        => FileOpenPolicy.Resolve(path, directory, findApplication, hasAssociation);

    // Capture the mouse monitor before launching: it may move while the editor initializes.
    public static void Open(string path, Action<string>? warning = null) => OpenCore(path, warning, false);

    /// <summary>Open a text file and navigate to the end after its Notepad-family editor is ready.</summary>
    public static void OpenAtEnd(string path, Action<string>? warning = null) => OpenCore(path, warning, true);

    private static void OpenCore(string path, Action<string>? warning, bool goToEnd)
    {
        var directory = Directory.Exists(path);
        if (!directory && !File.Exists(path)) throw new FileNotFoundException("File to open does not exist.", path);
        var target = Screen.FromPoint(Cursor.Position).WorkingArea;
        FileOpenPolicy.Open(path, directory, FindApplication, HasAssociation, Launch,
            IsUnavailableAssociation, warning);

        void Launch(FileOpenPlan plan)
        {
            // Resolve placement for each attempt: fallback may use Notepad++ even when the original
            // shell handler was another editor. Disposing Process never closes the editor window.
            var program = plan.UseShell ? AssociatedProgram(Path.GetExtension(path)) : plan.Program;
            var placeEditor = !directory && program != null && EditorPlacement.IsEditor(program);
            var before = placeEditor ? EditorPlacement.Windows() : null;
            var info = new ProcessStartInfo(plan.Program) { UseShellExecute = plan.UseShell };
            if (plan.Argument != null) info.ArgumentList.Add(plan.Argument);
            using var process = Process.Start(info);
            if (before != null) _ = EditorPlacement.FollowOpen(path, target, before, warning, goToEnd);
            else if (goToEnd) warning?.Invoke("The selected handler does not support automatic log navigation.");
        }
    }

    // ShellExecute can surface either a Win32 native error or a COM HRESULT; classify both.
    internal static bool IsUnavailableAssociation(Exception exception)
        => exception is System.ComponentModel.Win32Exception native &&
            (FileOpenPolicy.IsUnavailableAssociation(native.NativeErrorCode) || FileOpenPolicy.IsUnavailableAssociation(native.HResult));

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
