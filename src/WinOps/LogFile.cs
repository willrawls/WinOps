using System.Text;

namespace WinOps;

public sealed class LogFile(string directory)
{
    private readonly object _gate = new();
    public string Path { get; } = System.IO.Path.Combine(directory, "WinOps.log");

    public void Write(string message, Exception? exception = null)
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(Path) && new FileInfo(Path).Length >= 2 * 1024 * 1024)
                {
                    for (var i = 2; i >= 1; i--)
                        if (File.Exists($"{Path}.{i}")) File.Move($"{Path}.{i}", $"{Path}.{i + 1}", true);
                    File.Move(Path, $"{Path}.1", true);
                }
                File.AppendAllText(Path, $"{DateTimeOffset.Now:O} {message}{(exception is null ? "" : Environment.NewLine + exception)}{Environment.NewLine}", Encoding.UTF8);
            }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine($"WinOps log failed: {ex}"); }
        }
    }

    public void VerifyWritable()
    {
        using var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
    }
}
