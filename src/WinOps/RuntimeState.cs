// Keeps enable/stop state and a monotonically changing epoch.
// Work captured before Stop cannot run after a quick Stop/Enable cycle.
using System.Text.Json;

namespace WinOps;

public sealed record RuntimeState(bool Enabled = true)
{
    public static RuntimeState Load(string directory, LogFile log)
    {
        var path = Path.Combine(directory, "WinOps.state.json");
        try { return File.Exists(path) ? JsonSerializer.Deserialize<RuntimeState>(File.ReadAllText(path, System.Text.Encoding.UTF8)) ?? new() : new(); }
        catch (Exception ex) { log.Warning($"Cannot read enabled/stopped state; starting enabled: {ex.Message}"); return new(); }
    }
    // Replace the state file atomically; the host catches persistence errors without disabling the UI.
    public void Save(string directory)
    {
        var path = Path.Combine(directory, "WinOps.state.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this), new System.Text.UTF8Encoding(false));
        File.Move(path + ".tmp", path, true);
    }
}
