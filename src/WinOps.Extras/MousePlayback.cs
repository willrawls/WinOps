using System.Diagnostics;
using System.Drawing;
using System.Text;

namespace WinOps.Extras;

public sealed record MousePlaybackOptions
{
    public double Speed { get; init; } = 1;
    public TimeSpan StartDelay { get; init; } = TimeSpan.FromSeconds(3);
}

public static class MousePlayback
{
    /// <summary>Replay once. Escape or cancellation aborts, including during pauses/start delay.</summary>
    public static async Task PlayAsync(MouseSequence sequence, MousePlaybackOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        options ??= new();
        MouseTiming.ScalePause(0, options.Speed); // Validate speed even for empty recordings.
        if (options.StartDelay < TimeSpan.Zero || options.StartDelay > TimeSpan.FromMinutes(1)) throw new ArgumentOutOfRangeException(nameof(options));
        cancellationToken.ThrowIfCancellationRequested();
        // Validate every point before sending the first click. Monitor layouts may have changed since recording.
        foreach (var click in sequence.Clicks) DesktopMouse.ValidatePosition(new Point(click.X, click.Y));
        if (sequence.Clicks.Count == 0) return;
        await Pause(options.StartDelay, cancellationToken).ConfigureAwait(false);
        await MouseSequencePlayer.PlayAsync(sequence, options.Speed, Pause, click =>
        {
            CheckCancellation(cancellationToken);
            DesktopMouse.Click(new Point(click.X, click.Y), click.Button);
        }, cancellationToken).ConfigureAwait(false);
    }
    private static async Task Pause(TimeSpan delay, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        do
        {
            CheckCancellation(token);
            var remaining = delay - clock.Elapsed;
            if (remaining <= TimeSpan.Zero) return;
            await Task.Delay(remaining < TimeSpan.FromMilliseconds(25) ? remaining : TimeSpan.FromMilliseconds(25), token).ConfigureAwait(false);
        } while (true);
    }
    private static void CheckCancellation(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Native.EscapeDown) throw new OperationCanceledException("Mouse playback canceled with Escape.");
    }
}

public static class MouseSequenceFiles
{
    public static MouseSequence Load(string path)
    {
        // Bound disk reads as well as JSON parsing; recordings are small data files.
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > MouseSequence.MaximumJsonCharacters * 4L) throw new FormatException("Mouse sequence file is too large.");
        using var reader = new StreamReader(input, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return MouseSequence.ParseJson(reader.ReadToEnd());
    }
    public static void Save(string path, MouseSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        // The caller chooses the destination/overwrite policy. Replace only this unique temporary file.
        var temporary = Path.GetFullPath(path) + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, sequence.ToJson(), new UTF8Encoding(false)); File.Move(temporary, path, overwrite: false); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
