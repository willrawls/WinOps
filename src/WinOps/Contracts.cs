namespace WinOps;

/// <summary>Implement one public class named after its .cs file, with a public parameterless constructor.</summary>
public interface IWinOpsAction
{
    void Execute(ActionContext context);
}

/// <summary>The foreground window is captured when the hotkey is received, before work is queued.</summary>
public sealed record ActionContext(nint ForegroundWindow, Action<string> Log)
{
    public TriggerKind TriggerKind { get; init; } = TriggerKind.Hotkey;
    public string? FolderPath { get; init; }
    public string? FilePath { get; init; }
    public string? ChangedPath { get; init; }
    public WatcherChangeTypes? ChangeType { get; init; }
    public Action<string> Warning { get; init; } = _ => { };
    public Action<string> Error { get; init; } = _ => { };
}
