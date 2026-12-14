// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
using System; // Basic CLR types and time values.
using System.IO; // Use absolute paths and explicit UTF-8 for persistent files.
using System.Security.Cryptography;
using System.Text; // Encoding.UTF8 and efficient string construction.
using System.Text.Json;
using WinOps; // The shared action contract and host-provided context services.

public sealed class FileFingerprint : IWatchAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Create or refresh a JSON report containing a file's SHA-256 fingerprint and size. A watched file's deletion is recorded too. Reports are saved under Documents/WinOps/Reports; source files are unchanged.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.FileSystem;
    // Declares the file/folder input the host must supply before Execute.
    public ActionInputKind Input => ActionInputKind.File;
    // Environment variables expand in the host; this source value overrides a watch binding path.
    public string WatchPath => @"%USERPROFILE%\Documents\WinOps\Notes.txt";
    // Zero uses filesystem events; a positive whole-second value enables change polling.
    public TimeSpan WatchInterval => TimeSpan.Zero;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var file = Path.GetFullPath(context.FilePath ?? throw new ArgumentException("A full file path is required."));
        string hash = null;
        long? size = null;
        if (File.Exists(file))
        {
            // Allow editor replacement/writes while reading. A missing file is recorded as a deletion below.
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            size = input.Length; hash = Convert.ToHexString(SHA256.HashData(input));
        }
        var reports = Path.Combine(context.DataDirectory, "Reports"); Directory.CreateDirectory(reports);
        // Keep generated output outside the watched source to avoid feeding report writes back into the watch.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.ToUpperInvariant())))[..12];
        var path = Path.Combine(reports, "FileFingerprint-" + key + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { FilePath = file, Exists = hash != null, SizeBytes = size, SHA256 = hash, GeneratedUtc = DateTimeOffset.UtcNow }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (context.IsManual || context.TriggerKind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse) context.Notify("File fingerprint saved: " + path);
    }
}
