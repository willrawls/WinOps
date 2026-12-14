// Manages the current user Startup shortcut with the executable directory as its working directory.
// This does not install a service or require machine-wide startup privileges.
using System.Runtime.InteropServices;

namespace WinOps;

public static class StartupShortcut
{
    public static string ShortcutPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "WinOps.lnk");

    // Quote the executable through shortcut properties, not a shell command; keep the install path portable within the local project.
    public static void Install()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot determine WinOps executable path.");
        if (!Path.GetFileName(executable).Equals("WinOps.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run WinOps.exe directly to install its startup shortcut.");
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        dynamic shell = Activator.CreateInstance(type)!;
        object? shortcutObject = null;
        try
        {
            dynamic shortcut = shell.CreateShortcut(ShortcutPath);
            shortcutObject = shortcut;
            shortcut.TargetPath = executable;
            shortcut.WorkingDirectory = AppContext.BaseDirectory;
            shortcut.Description = "WinOps configurable global hotkeys";
            shortcut.Save();
        }
        finally
        {
            if (shortcutObject != null) Marshal.FinalReleaseComObject(shortcutObject);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    public static void Uninstall() => File.Delete(ShortcutPath);
}
