using System.Text.Json;

namespace WinOps;

public sealed class ExecutionGate
{
    private int _epoch;
    private int _enabled = 1;
    public bool Enabled => Volatile.Read(ref _enabled) != 0;
    public int Epoch => Volatile.Read(ref _epoch);
    public bool Allows(int epoch) => Enabled && Epoch == epoch;
    public void SetEnabled(bool value)
    {
        Interlocked.Increment(ref _epoch);
        Volatile.Write(ref _enabled, value ? 1 : 0);
    }
}

public sealed record RuntimeState(bool Enabled = true)
{
    public static RuntimeState Load(string directory, LogFile log)
    {
        var path = Path.Combine(directory, "WinOps.state.json");
        try { return File.Exists(path) ? JsonSerializer.Deserialize<RuntimeState>(File.ReadAllText(path, System.Text.Encoding.UTF8)) ?? new() : new(); }
        catch (Exception ex) { log.Warning($"Cannot read enabled/stopped state; starting enabled: {ex.Message}"); return new(); }
    }
    public void Save(string directory)
    {
        var path = Path.Combine(directory, "WinOps.state.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this), new System.Text.UTF8Encoding(false));
        File.Move(path + ".tmp", path, true);
    }
}
