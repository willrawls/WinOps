// Persists the last browsing directory separately from executable configuration and action data.
// Missing or corrupt preferences fall back to Documents/WinOps.
using System.Text;
using System.Text.Json;

namespace WinOps;

public sealed class DialogPreferences(string directory, Action<Exception>? reportError = null, string? defaultDirectory = null)
{
    // Optional arrays keep existing settings files compatible. Recent file/folder values are deliberately separate.
    private sealed record Settings(string LastDirectory, string[]? RecentFiles = null, string[]? RecentFolders = null);
    private static readonly object Gate = new();
    private string SettingsPath => Path.Combine(directory, "WinOps.dialogs.json");
    // Create the initial browsing directory when needed; stale selections should not strand a file dialog.
    public string CurrentDirectory()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                if (settings != null && Path.IsPathFullyQualified(settings.LastDirectory) && Directory.Exists(settings.LastDirectory)) return settings.LastDirectory;
            }
        }
        catch (Exception ex) { reportError?.Invoke(ex); }
        var fallback = defaultDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "WinOps");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    // Store only an existing absolute directory, using a temporary file to avoid partial JSON.
    public void RememberDirectory(string path)
    {
        path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        lock (Gate) Save(Read() with { LastDirectory = path });
    }

    public IReadOnlyList<string> RecentPaths(bool folder)
    {
        lock (Gate)
        {
            var settings = Read();
            return Clean(folder ? settings.RecentFolders : settings.RecentFiles);
        }
    }

    // Only successful path acceptance calls this; unfinished edits and canceled dialogs do not enter history.
    public void RememberPath(string path, bool folder)
    {
        path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
        lock (Gate)
        {
            var settings = Read();
            var recent = Clean(new[] { path }.Concat(folder ? settings.RecentFolders ?? [] : settings.RecentFiles ?? []).ToArray());
            Save(folder ? settings with { RecentFolders = recent } : settings with { RecentFiles = recent });
        }
    }

    // Remove a history value only. This never deletes or changes the actual file/folder.
    public void ForgetPath(string path, bool folder)
    {
        lock (Gate)
        {
            var settings = Read();
            var recent = Clean(folder ? settings.RecentFolders : settings.RecentFiles)
                .Where(value => !value.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray();
            Save(folder ? settings with { RecentFolders = recent } : settings with { RecentFiles = recent });
        }
    }

    private static string[] Clean(string[]? paths) => (paths ?? []).Where(path => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path))
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToArray();

    private Settings Read()
    {
        try { if (File.Exists(SettingsPath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath, Encoding.UTF8)) ?? new(""); }
        catch (Exception ex) { reportError?.Invoke(ex); }
        return new("");
    }
    private void Save(Settings settings)
    {
        File.WriteAllText(SettingsPath + ".tmp", JsonSerializer.Serialize(settings), new UTF8Encoding(false));
        File.Move(SettingsPath + ".tmp", SettingsPath, true);
    }
}
