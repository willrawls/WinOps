// These assertions call only Core. All waits/clicks are fake delegates, never Windows input.
using System.Drawing;
using System.Text.Json;
using WinOps.Extras;

internal static partial class Program
{
    private static void ExtrasLogic()
    {
        Test("Recording computes the initial and between-click pauses", () =>
        {
            var builder = new MouseSequenceBuilder(); builder.Add(ClickButton.Left, new(-100, 20), 250); builder.Add(ClickButton.Right, new(60, -30), 1000);
            var sequence = builder.Build(); Equal(sequence.Clicks[0], new MouseClick(-100, 20, ClickButton.Left, 250)); Equal(sequence.Clicks[1].PauseMilliseconds, 750); Equal(sequence.Duration, TimeSpan.FromSeconds(1));
        });
        Test("Builder snapshots cannot be changed by later recording", () =>
        {
            var builder = new MouseSequenceBuilder(); builder.Add(ClickButton.Left, new(0, 0), 1); var first = builder.Build(); builder.Add(ClickButton.Middle, new(2, 3), 2); Equal(first.Clicks.Count, 1);
        });
        Test("Recording rejects backwards timestamps and invalid buttons", () =>
        {
            var builder = new MouseSequenceBuilder(); builder.Add(ClickButton.Left, new(0, 0), 20);
            Throws<ArgumentOutOfRangeException>(() => builder.Add(ClickButton.Right, new(0, 0), 19));
            Throws<ArgumentOutOfRangeException>(() => builder.Add((ClickButton)99, new(0, 0), 30)); Equal(builder.Count, 1);
        });
        Test("Recording and sequence enforce count and duration bounds", () =>
        {
            Throws<ArgumentException>(() => new MouseSequence(Enumerable.Repeat(new MouseClick(0, 0, ClickButton.Left, 0), MouseSequence.MaximumClicks + 1)));
            Throws<ArgumentException>(() => new MouseSequence([new(0, 0, ClickButton.Left, MouseSequence.MaximumDurationMilliseconds), new(0, 0, ClickButton.Left, 1)]));
            var builder = new MouseSequenceBuilder(); Throws<ArgumentOutOfRangeException>(() => builder.Add(ClickButton.Left, new(0, 0), MouseSequence.MaximumDurationMilliseconds + 1L));
        });
        Test("Sequence constructor snapshots input and rejects negative or null clicks", () =>
        {
            MouseClick[] input = [new(1, 2, ClickButton.Left, 0)]; var sequence = new MouseSequence(input); input[0] = new(3, 4, ClickButton.Right, 0); Equal(sequence.Clicks[0].X, 1);
            Throws<ArgumentException>(() => new MouseSequence([new(0, 0, ClickButton.Left, -1)])); Throws<ArgumentException>(() => new MouseSequence([null!]));
        });
        Test("Mouse JSON round-trips every button, physical coordinates and pauses", () =>
        {
            var input = new MouseSequence(Enum.GetValues<ClickButton>().Select((b, i) => new MouseClick(-i, i, b, i * 20)));
            var output = MouseSequence.ParseJson(input.ToJson()); Equal(output.Clicks.Count, input.Clicks.Count); Equal(output.Duration, input.Duration);
            for (var i = 0; i < input.Clicks.Count; i++) Equal(output.Clicks[i], input.Clicks[i]);
        });
        Test("Mouse JSON rejects malformed, missing, future and oversized documents", () =>
        {
            Throws<JsonException>(() => MouseSequence.ParseJson("bad JSON")); Throws<FormatException>(() => MouseSequence.ParseJson("null"));
            Throws<FormatException>(() => MouseSequence.ParseJson("{\"Version\":2,\"Clicks\":[]}")); Throws<FormatException>(() => MouseSequence.ParseJson("{\"Version\":1}"));
            Throws<FormatException>(() => MouseSequence.ParseJson(new string(' ', MouseSequence.MaximumJsonCharacters + 1)));
            Throws<ArgumentException>(() => MouseSequence.ParseJson("{\"Version\":1,\"Clicks\":[{\"X\":0,\"Y\":0,\"Button\":99,\"PauseMilliseconds\":0}]}"));
        });
        Test("Offset returns a new sequence and detects coordinate overflow", () =>
        {
            var sequence = new MouseSequence([new(2, 3, ClickButton.Left, 40)]); Equal(sequence.Offset(-10, 20).Clicks[0], new MouseClick(-8, 23, ClickButton.Left, 40)); Equal(sequence.Clicks[0].X, 2);
            Throws<OverflowException>(() => sequence.Offset(int.MaxValue, 0));
        });
        Test("Pause scaling validates finite bounded speed", () =>
        {
            Equal(MouseTiming.ScalePause(1000, 2), TimeSpan.FromMilliseconds(500)); Equal(MouseTiming.ScalePause(1000, 0.5), TimeSpan.FromSeconds(2));
            foreach (var speed in new[] { 0, -1, 0.09, 10.1, double.NaN, double.PositiveInfinity }) Throws<ArgumentOutOfRangeException>(() => MouseTiming.ScalePause(0, speed));
        });
        Test("Absolute coordinate mapping supports negative monitors and both edges", () =>
        {
            var desktop = new Rectangle(-1280, -100, 3200, 1180); Equal(MouseTiming.Normalize(new(-1280, -100), desktop), Point.Empty);
            Equal(MouseTiming.Normalize(new(1919, 1079), desktop), new Point(65535, 65535));
            Throws<ArgumentOutOfRangeException>(() => MouseTiming.Normalize(new(1920, 0), desktop)); Throws<ArgumentOutOfRangeException>(() => MouseTiming.Normalize(new(0, 0), new(0, 0, 1, 100)));
        });
        Test("Monitor gaps are excluded even inside the virtual bounding rectangle", () =>
        {
            Rectangle[] displays = [new(-1280, 0, 1280, 720), new(200, 0, 1920, 1080)];
            Equal(MouseTiming.IsOnDisplay(new(100, 100), displays), false); Equal(MouseTiming.IsOnDisplay(new(-100, 100), displays), true);
        });
        Test("Pure playback preserves pause-before-click order and speed", () =>
        {
            var steps = new List<string>(); var sequence = new MouseSequence([new(1, 2, ClickButton.Left, 100), new(3, 4, ClickButton.Right, 300)]);
            MouseSequencePlayer.PlayAsync(sequence, 2, (pause, _) => { steps.Add("pause:" + pause.TotalMilliseconds); return Task.CompletedTask; }, click => steps.Add("click:" + click.X)).GetAwaiter().GetResult();
            Equal(string.Join('|', steps), "pause:50|click:1|pause:150|click:3");
        });
        Test("Pure playback stops before a click when canceled during its pause", () =>
        {
            using var cancel = new CancellationTokenSource(); var clicks = 0;
            Throws<OperationCanceledException>(() => MouseSequencePlayer.PlayAsync(new MouseSequence([new(1, 2, ClickButton.Left, 100)]), 1,
                (_, _) => { cancel.Cancel(); return Task.CompletedTask; }, _ => clicks++, cancel.Token).GetAwaiter().GetResult()); Equal(clicks, 0);
        });
        Test("Pure playback stops after sink failure", () =>
        {
            var clicks = 0;
            Throws<InvalidOperationException>(() => MouseSequencePlayer.PlayAsync(new MouseSequence([new(1, 2, ClickButton.Left, 1), new(3, 4, ClickButton.Right, 2)]), 1,
                (_, _) => Task.CompletedTask, _ => { clicks++; throw new InvalidOperationException(); }).GetAwaiter().GetResult()); Equal(clicks, 1);
        });
        Test("Empty sequences perform no effects and still validate speed/cancellation", () =>
        {
            var empty = new MouseSequence([]); Equal(MouseSequence.ParseJson(empty.ToJson()).Clicks.Count, 0);
            MouseSequencePlayer.PlayAsync(empty, 1, (_, _) => throw new Exception(), _ => throw new Exception()).GetAwaiter().GetResult();
            Throws<ArgumentOutOfRangeException>(() => MouseSequencePlayer.PlayAsync(empty, 0, (_, _) => Task.CompletedTask, _ => { }).GetAwaiter().GetResult());
        });
    }
}
