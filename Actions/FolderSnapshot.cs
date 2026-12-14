// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
using System; // Basic CLR types and time values.
using System.Collections.Generic;
using System.IO; // Use absolute paths and explicit UTF-8 for persistent files.
using System.Linq;
using System.Security.Cryptography;
using System.Text; // Encoding.UTF8 and efficient string construction.
using System.Text.Json;
using WinOps; // The shared action contract and host-provided context services.

public sealed class FolderSnapshot : IWatchAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Create or refresh a JSON inventory of a folder's immediate children, including file sizes and UTC modification times. Reports are saved under Documents/WinOps/Reports; source files are unchanged.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.FileSystem;
    // Declares the file/folder input the host must supply before Execute.
    public ActionInputKind Input => ActionInputKind.Folder;
    // Environment variables expand in the host; this source value overrides a watch binding path.
    public string WatchPath => @"%USERPROFILE%\Documents\WinOps\Inbox";
    // Zero uses filesystem events; a positive whole-second value enables change polling.
    public TimeSpan WatchInterval => TimeSpan.Zero;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var folder = context.FolderPath ?? throw new ArgumentException("A folder path is required.");
        if (!Directory.Exists(folder)) { context.Warning("Folder is unavailable: " + folder); return; }
        var entries = new DirectoryInfo(folder).EnumerateFileSystemInfos().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => new { f.Name, Kind = f is DirectoryInfo ? "Folder" : "File", SizeBytes = f is FileInfo file ? (long?)file.Length : null, LastWriteUtc = f.LastWriteTimeUtc }).ToArray();
        var reports = Path.Combine(context.DataDirectory, "Reports"); Directory.CreateDirectory(reports);
        // A stable path-derived report name avoids overwriting reports for different watched folders.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).ToUpperInvariant())))[..12];
        var path = Path.Combine(reports, "FolderSnapshot-" + key + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { FolderPath = Path.GetFullPath(folder), GeneratedUtc = DateTimeOffset.UtcNow, Entries = entries }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (context.IsManual || context.TriggerKind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse) context.Notify("Folder snapshot saved: " + path);
    }
}
