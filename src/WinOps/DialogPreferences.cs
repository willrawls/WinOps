// Persists the last browsing directory separately from executable configuration and action data.
// Missing or corrupt preferences fall back to Documents/WinOps.
using System.Text;
using System.Text.Json;

namespace WinOps;

public sealed class DialogPreferences(string directory, Action<Exception>? reportError = null, string? defaultDirectory = null)
{
    private sealed record Settings(string LastDirectory);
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
        File.WriteAllText(SettingsPath + ".tmp", JsonSerializer.Serialize(new Settings(path)), new UTF8Encoding(false));
        File.Move(SettingsPath + ".tmp", SettingsPath, true);
    }
}
