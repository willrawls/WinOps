// Invalidates previously captured work when Enabled/Stopped changes. No triggers are registered here.
namespace WinOps;

public sealed class ExecutionGate
{
    private int _epoch;
    private int _enabled = 1;
    public bool Enabled => Volatile.Read(ref _enabled) != 0;
    public int Epoch => Volatile.Read(ref _epoch);
    public bool Allows(int epoch) => Enabled && Epoch == epoch;
    // Increment the epoch on every toggle so old callbacks cannot become valid again when enabled.
    public void SetEnabled(bool value)
    {
        Interlocked.Increment(ref _epoch);
        Volatile.Write(ref _enabled, value ? 1 : 0);
    }
}

