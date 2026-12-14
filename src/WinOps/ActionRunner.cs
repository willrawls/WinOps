namespace WinOps;

public sealed class ActionRunner(LogFile log, Action<string> reportError)
{
    private int _busy;
    public bool IsBusy => Volatile.Read(ref _busy) != 0;

    public async Task<bool> RunAsync(string name, CompiledAction action, nint foregroundWindow)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            log.Write($"Skipped '{name}': another action is still running.");
            return false;
        }
        try
        {
            await Task.Run(() => action.Execute(new ActionContext(foregroundWindow, message => log.Write($"[{name}] {message}"))));
            log.Write($"Executed '{name}'.");
            return true;
        }
        catch (Exception ex)
        {
            log.Write($"Action '{name}' failed.", ex);
            reportError($"Action '{name}' failed. See WinOps.log for details.");
            return false;
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }
}
