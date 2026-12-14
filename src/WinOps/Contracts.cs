namespace WinOps;

/// <summary>Implement one public class named after its .cs file, with a public parameterless constructor.</summary>
public interface IWinOpsAction
{
    string Description { get; }
    ActionCategory Category => ActionCategory.Common;
    ActionInputKind Input => ActionInputKind.None;
    void Execute(ActionContext context);
}

public interface IWatchAction : IWinOpsAction
{
    string WatchPath { get; }
    TimeSpan WatchInterval { get; }
}

public sealed record WatchSettings(string Path, TimeSpan Interval);

public enum ActionCategory { Window, Mouse, Keyboard, FileSystem, Common }
public enum ActionInputKind { None, Folder, File, FolderOrFile }
public sealed record ActionMetadata(string Name, string Description, ActionCategory Category, ActionInputKind Input, WatchSettings? Watch = null);

/// <summary>The foreground window is captured when the hotkey is received, before work is queued.</summary>
public sealed record ActionContext(nint ForegroundWindow, Action<string> Log)
{
    public TriggerKind TriggerKind { get; init; } = TriggerKind.Hotkey;
    public bool IsManual { get; init; }
    public string DataDirectory { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "WinOps");
    public string? FolderPath { get; init; }
    public string? FilePath { get; init; }
    public string? ChangedPath { get; init; }
    public WatcherChangeTypes? ChangeType { get; init; }
    public Action<string> Warning { get; init; } = _ => { };
    public Action<string> Error { get; init; } = _ => { };
    public Action<string> Notify { get; init; } = _ => { };
    public Action<string> CopyText { get; init; } = _ => throw new InvalidOperationException("Clipboard service is unavailable in this action context.");
}
