using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinOps;

public sealed class FolderSnapshot : IWatchAction
{
    public string Description => "Create or refresh a JSON inventory of a folder's immediate children, including file sizes and UTC modification times. Reports are saved under Documents/WinOps/Reports; source files are unchanged.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.Folder;
    public string WatchPath => @"%USERPROFILE%\Documents\WinOps\Inbox";
    public TimeSpan WatchInterval => TimeSpan.Zero;

    public void Execute(ActionContext context)
    {
        var folder = context.FolderPath ?? throw new ArgumentException("A folder path is required.");
        if (!Directory.Exists(folder)) { context.Warning("Folder is unavailable: " + folder); return; }
        var entries = new DirectoryInfo(folder).EnumerateFileSystemInfos().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => new { f.Name, Kind = f is DirectoryInfo ? "Folder" : "File", SizeBytes = f is FileInfo file ? (long?)file.Length : null, LastWriteUtc = f.LastWriteTimeUtc }).ToArray();
        var reports = Path.Combine(context.DataDirectory, "Reports"); Directory.CreateDirectory(reports);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).ToUpperInvariant())))[..12];
        var path = Path.Combine(reports, "FolderSnapshot-" + key + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { FolderPath = Path.GetFullPath(folder), GeneratedUtc = DateTimeOffset.UtcNow, Entries = entries }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (context.IsManual || context.TriggerKind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse) context.Notify("Folder snapshot saved: " + path);
    }
}
