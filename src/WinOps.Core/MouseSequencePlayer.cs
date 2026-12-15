// A pure playback engine. Effects and waiting are injected; this is the same ordering used by Extras.
namespace WinOps.Extras;

public static class MouseSequencePlayer
{
    public static async Task PlayAsync(MouseSequence sequence, double speed,
        Func<TimeSpan, CancellationToken, Task> pause, Action<MouseClick> click,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ArgumentNullException.ThrowIfNull(pause);
        ArgumentNullException.ThrowIfNull(click);
        MouseTiming.ScalePause(0, speed);
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var item in sequence.Clicks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await pause(MouseTiming.ScalePause(item.PauseMilliseconds, speed), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            click(item);
        }
    }
}
