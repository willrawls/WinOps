namespace WinOps;

/// <summary>Implement one public class named after its .cs file, with a public parameterless constructor.</summary>
public interface IWinOpsAction
{
    void Execute(ActionContext context);
}

/// <summary>The foreground window is captured when the hotkey is received, before work is queued.</summary>
public sealed record ActionContext(nint ForegroundWindow, Action<string> Log);
