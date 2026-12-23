// Writes only startup, shutdown, warnings and errors beside the executable, with bounded rotation.
// Normal reloads and successful actions stay quiet.
using System.Text;

namespace WinOps;

public sealed class LogFile(string directory)
{
    private readonly object _gate = new();
    public string Path { get; } = System.IO.Path.Combine(directory, "WinOps.log");

    public void Startup(string message) => Append("STARTUP", message);
    public void Shutdown(string message) => Append("SHUTDOWN", message);
    public void Warning(string message) => Append("WARNING", message);
    public void Error(string message, Exception? exception = null) => Append("ERROR", message, exception);

    // Compatibility for existing integrations: unclassified messages are warnings.
    public void Write(string message, Exception? exception = null)
        => Append(exception is null ? "WARNING" : "ERROR", message, exception);

    private void Append(string category, string message, Exception? exception = null)
    {
        // Actions and UI callbacks may log concurrently; rotate and append as one serialized operation.
        lock (_gate)
        {
            try
            {
                if (File.Exists(Path) && new FileInfo(Path).Length >= 2 * 1024 * 1024)
                {
                    // Move older backups first to retain the newest three rotations.
                    for (var i = 2; i >= 1; i--)
                        if (File.Exists($"{Path}.{i}")) File.Move($"{Path}.{i}", $"{Path}.{i + 1}", true);
                    File.Move(Path, $"{Path}.1", true);
                }
                File.AppendAllText(Path, $"{DateTimeOffset.Now:O} [{category}] {message}{(exception is null ? "" : Environment.NewLine + exception)}{Environment.NewLine}", Encoding.UTF8);
            }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine($"WinOps log failed: {ex}"); }
        }
    }

    public void VerifyWritable()
    {
        // Detect a non-writable install directory before startup continues into tray initialization.
        using var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
    }

    // The UI explicitly requests this. Serialize with rotation/appends; keep archived logs intact.
    public void Clear()
    {
        lock (_gate) File.WriteAllText(Path, "", new UTF8Encoding(false));
    }
}
