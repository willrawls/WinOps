// Windows adapters only. This entire executable is CI-only on the protected local desktop.
using System.Drawing;
using System.Runtime.InteropServices;
using WinOps;
using WinOps.Extras;

internal static partial class Program
{
    private static void ExtrasChecks(string[] args)
    {
        Check("Shared Reports directory helper is idempotent and preserves contents", () =>
        {
            var context = new ActionContext(0, _ => { }) { DataDirectory = Path.Combine(Temp, "shared-reports") };
            var path = context.EnsureReportsDirectory(); Equal(path, Path.Combine(context.DataDirectory, "Reports"));
            File.WriteAllText(Path.Combine(path, "preserve.txt"), "keep");
            Equal(context.EnsureReportsDirectory(), path); Equal(File.ReadAllText(Path.Combine(path, "preserve.txt")), "keep");
        });
        Check("Extras files round-trip without overwriting an existing recording", () =>
        {
            var path = Path.Combine(Temp, "sequence.json"); var sequence = new MouseSequence([new(-10, 20, ClickButton.Left, 50)]);
            MouseSequenceFiles.Save(path, sequence); Equal(MouseSequenceFiles.Load(path).Clicks.Single(), sequence.Clicks.Single());
            Throws<IOException>(() => MouseSequenceFiles.Save(path, new MouseSequence([])));
            Equal(MouseSequenceFiles.Load(path).Clicks.Count, 1); Equal(Directory.GetFiles(Temp, "sequence.json.*.tmp").Length, 0);
        });
        Check("Extras rejects invalid recording settings and pre-canceled work without input", () =>
        {
            Throws(() => MouseRecorder.RecordAsync(new MouseRecordingOptions { MaximumDuration = TimeSpan.Zero }));
            Throws(() => MouseRecorder.RecordAsync(new MouseRecordingOptions { MaximumClicks = 0 }));
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            Throws<OperationCanceledException>(() => MouseRecorder.RecordAsync(cancellationToken: canceled.Token).GetAwaiter().GetResult());
            Throws<OperationCanceledException>(() => MousePlayback.PlayAsync(new MouseSequence([]), cancellationToken: canceled.Token).GetAwaiter().GetResult());
        });
        if (!args.Contains("--extras-desktop")) return;
        Check("Explicit mouse recorder stops on timeout/cancellation and releases its thread", () =>
        {
            var limited = MouseRecorder.RecordAsync(new MouseRecordingOptions { MaximumDuration = TimeSpan.FromMilliseconds(150) });
            PumpUntil(() => limited.IsCompleted); Equal(limited.GetAwaiter().GetResult().Clicks.Count, 0);
            using var cancel = new CancellationTokenSource();
            var canceled = MouseRecorder.RecordAsync(cancellationToken: cancel.Token); cancel.CancelAfter(150);
            PumpUntil(() => canceled.IsCompleted); Throws<OperationCanceledException>(() => canceled.GetAwaiter().GetResult());
        });
        Check("Native mouse recording and playback operate on a dedicated CI window", () =>
        {
            var previous = Cursor.Position;
            using var form = new Form { Text = "WinOps Extras CI click target", StartPosition = FormStartPosition.CenterScreen, Size = new Size(400, 250) };
            var received = 0; form.MouseDown += (_, _) => received++;
            form.Show(); form.Activate(); Application.DoEvents();
            try
            {
                var point = form.PointToScreen(new Point(100, 100));
                Equal(WindowTools.IsApplicationWindow(form.Handle), true); Equal(WindowTools.RequireApplicationWindow(form.Handle), form.Handle);
                Contains(WindowTools.GetTitle(form.Handle), "Extras CI"); Equal(WindowTools.GetProcessId(form.Handle), (uint)Environment.ProcessId);
                Equal(WindowTools.GetBounds(form.Handle).Width, form.Bounds.Width);
                Throws(() => WindowTools.RequireApplicationWindow(0));
                var recorded = MouseRecorder.RecordAsync(new MouseRecordingOptions { MaximumDuration = TimeSpan.FromSeconds(2), IncludeInjectedClicks = true });
                // The hook lives on its own STA; give it time to enter its message loop without blocking UI pumping.
                var start = Environment.TickCount64;
                PumpUntil(() => Environment.TickCount64 - start >= 350);
                DesktopMouse.Click(point, ClickButton.Left);
                start = Environment.TickCount64; PumpUntil(() => Environment.TickCount64 - start >= 100);
                DesktopMouse.Click(new Point(point.X + 20, point.Y + 10), ClickButton.Middle);
                PumpUntil(() => recorded.IsCompleted);
                var sequence = recorded.GetAwaiter().GetResult(); Equal(sequence.Clicks.Count, 2);
                Equal(sequence.Clicks[0].Button, ClickButton.Left); Equal(sequence.Clicks[1].Button, ClickButton.Middle);
                Equal(new Point(sequence.Clicks[0].X, sequence.Clicks[0].Y), point);
                Equal(sequence.Clicks[1].PauseMilliseconds >= 75, true);
                Application.DoEvents(); var before = received;
                var replay = MousePlayback.PlayAsync(sequence, new MousePlaybackOptions { StartDelay = TimeSpan.Zero });
                PumpUntil(() => replay.IsCompleted); replay.GetAwaiter().GetResult(); Application.DoEvents();
                Equal(received >= before + 2, true);
            }
            finally { Cursor.Position = previous; form.Close(); Application.DoEvents(); }
        });
    }
    // Preserve typed-exception assertions without changing the older runner's string-error helper.
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}
