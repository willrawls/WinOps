// Public API shared by the host and dynamically compiled action sources.
// Keep defaults backward-compatible: existing actions rely on optional metadata members.
namespace WinOps;

/// <summary>Implement one public class named after its .cs file, with a public parameterless constructor.</summary>
public interface IWinOpsAction
{
    // Read during compilation for tooltips/docs. Constructors and getters must not perform work.
    string Description { get; }
    // Optional defaults preserve compatibility with minimal actions implementing only Description and Execute.
    ActionCategory Category => ActionCategory.Common;
    ActionInputKind Input => ActionInputKind.None;
    // Positional argument descriptions used by the configuration editor; keep getters side-effect free.
    IReadOnlyList<ActionParameter> Parameters => Array.Empty<ActionParameter>();
    // Synchronous contract: the host catches exceptions only while this call remains on its serialized worker.
    void Execute(ActionContext context);
}

public interface IWatchAction : IWinOpsAction
{
    // The host expands environment variables and validates existence when loading the watch binding.
    string WatchPath { get; }
    // Zero selects filesystem events; positive whole seconds select polling, not unconditional scheduled execution.
    TimeSpan WatchInterval { get; }
}

/// <summary>The foreground window is captured when the hotkey is received, before work is queued.</summary>
public sealed record ActionContext(nint ForegroundWindow, Action<string> Log)
{
    // IsManual is authoritative for tray runs; those contexts retain TriggerKind.Hotkey as the default.
    public TriggerKind TriggerKind { get; init; } = TriggerKind.Hotkey;
    public bool IsManual { get; init; }
    public string DataDirectory { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "WinOps");
    /// <summary>Create/return the shared Reports directory. Call explicitly during Execute, never from metadata getters.</summary>
    public string EnsureReportsDirectory()
    {
        var path = Path.Combine(DataDirectory, "Reports");
        Directory.CreateDirectory(path);
        return path;
    }
    // Paths come from declared-input dialogs or watches, and can disappear between dispatch and execution.
    public string? FolderPath { get; init; }
    public string? FilePath { get; init; }
    /// <summary>Literal string arguments from ActionName(arg1,arg2) in configuration.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];
    // Watch burst/polling information; ChangedPath may identify a child rather than the configured watch root.
    public string? ChangedPath { get; init; }
    public WatcherChangeTypes? ChangeType { get; init; }
    // The host replaces these services for real executions. Log is diagnostic trace, not routine persistent logging.
    public Action<string> Warning { get; init; } = _ => { };
    public Action<string> Error { get; init; } = _ => { };
    public Action<string> Notify { get; init; } = _ => { };
    /// <summary>Review a read-only copy plan on the UI thread. Null means cancel; default fails closed.</summary>
    public Func<CopyPreview, IReadOnlyList<string>?> ReviewCopy { get; init; } = _ => null;
    // Clipboard.SetText must run on the host's STA thread, so actions should use this delegate instead.
    public Action<string> CopyText { get; init; } = _ => throw new InvalidOperationException("Clipboard service is unavailable in this action context.");
}
