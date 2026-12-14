using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinOps;

public sealed class FileFingerprint : IWatchAction
{
    public string Description => "Create or refresh a JSON report containing a file's SHA-256 fingerprint and size. A watched file's deletion is recorded too. Reports are saved under Documents/WinOps/Reports; source files are unchanged.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.File;
    public string WatchPath => @"%USERPROFILE%\Documents\WinOps\Notes.txt";
    public TimeSpan WatchInterval => TimeSpan.Zero;

    public void Execute(ActionContext context)
    {
        var file = Path.GetFullPath(context.FilePath ?? throw new ArgumentException("A full file path is required."));
        string hash = null;
        long? size = null;
        if (File.Exists(file))
        {
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            size = input.Length; hash = Convert.ToHexString(SHA256.HashData(input));
        }
        var reports = Path.Combine(context.DataDirectory, "Reports"); Directory.CreateDirectory(reports);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.ToUpperInvariant())))[..12];
        var path = Path.Combine(reports, "FileFingerprint-" + key + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { FilePath = file, Exists = hash != null, SizeBytes = size, SHA256 = hash, GeneratedUtc = DateTimeOffset.UtcNow }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (context.IsManual || context.TriggerKind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse) context.Notify("File fingerprint saved: " + path);
    }
}
