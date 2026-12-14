// Contains ordinary action failures and serializes execution.
// Busy or stopped triggers are discarded instead of building an unbounded work queue.
namespace WinOps;

public sealed class ActionRunner(LogFile log, Action<string> reportError)
{
    private int _busy;
    public bool IsBusy => Volatile.Read(ref _busy) != 0;

    // Gate execution before queuing and again on the worker, so Stop invalidates pending dispatch.
    public async Task<bool> RunAsync(string name, CompiledAction action, nint foregroundWindow)
        => await RunAsync(name, action, new ActionContext(foregroundWindow, message => System.Diagnostics.Trace.WriteLine(message)));

    // Gate execution before queuing and again on the worker, so Stop invalidates pending dispatch.
    public async Task<bool> RunAsync(string name, CompiledAction action, ActionContext context, Func<bool>? canExecute = null)
    {
        if (canExecute != null && !canExecute()) return false;
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            log.Warning($"Skipped '{name}': another action is still running.");
            return false;
        }
        try
        {
            return await Task.Run(() =>
            {
                if (canExecute != null && !canExecute()) return false;
                action.Execute(context with
                {
                    Warning = message => log.Warning($"[{name}] {message}"),
                    Error = message => log.Error($"[{name}] {message}")
                });
                return true;
            });
        }
        catch (Exception ex)
        {
            log.Error($"Action '{name}' failed.", ex);
            reportError($"Action '{name}' failed. See WinOps.log for details.");
            return false;
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }
}
