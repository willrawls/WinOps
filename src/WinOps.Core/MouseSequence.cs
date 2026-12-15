// Pure recording data/timing. Loading this assembly never reads input or starts a recorder.
using System.Collections.ObjectModel;
using System.Drawing;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinOps.Extras;

public enum ClickButton { Left, Right, Middle, XButton1, XButton2 }

/// <summary>Physical desktop pixels (including negative coordinates), and pause before this click.</summary>
public sealed record MouseClick(int X, int Y, ClickButton Button, int PauseMilliseconds);

/// <summary>A bounded, versioned data format: no script, command line, or executable payload.</summary>
public sealed class MouseSequence
{
    public const int CurrentVersion = 1;
    public const int MaximumClicks = 10000;
    public const int MaximumDurationMilliseconds = 3600000;
    public const int MaximumJsonCharacters = 2000000;
    private readonly ReadOnlyCollection<MouseClick> _clicks;
    private sealed record Document(int Version, MouseClick[]? Clicks);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter<ClickButton>() } };
    public IReadOnlyList<MouseClick> Clicks => _clicks;
    public TimeSpan Duration { get; }

    public MouseSequence(IEnumerable<MouseClick> clicks)
    {
        ArgumentNullException.ThrowIfNull(clicks);
        // Stop enumerating at the limit, rather than materializing an unbounded input.
        var values = clicks.Take(MaximumClicks + 1).ToArray();
        if (values.Length > MaximumClicks) throw new ArgumentException("A sequence supports at most 10000 clicks.", nameof(clicks));
        long milliseconds = 0;
        foreach (var click in values)
        {
            if (click == null || !Enum.IsDefined(click.Button) || click.PauseMilliseconds < 0)
                throw new ArgumentException("Each click needs a supported button and a nonnegative pause.", nameof(clicks));
            milliseconds += click.PauseMilliseconds;
            if (milliseconds > MaximumDurationMilliseconds) throw new ArgumentException("A sequence must fit within one hour.", nameof(clicks));
        }
        _clicks = Array.AsReadOnly(values);
        Duration = TimeSpan.FromMilliseconds(milliseconds);
    }

    public string ToJson() => JsonSerializer.Serialize(new Document(CurrentVersion, _clicks.ToArray()), Json);
    public static MouseSequence ParseJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaximumJsonCharacters) throw new FormatException("Mouse sequence JSON is too large.");
        var data = JsonSerializer.Deserialize<Document>(json, Json) ?? throw new FormatException("Missing mouse sequence document.");
        if (data.Version != CurrentVersion || data.Clicks == null) throw new FormatException("Unsupported sequence version or missing Clicks array.");
        return new MouseSequence(data.Clicks);
    }

    // Return a new sequence. Never modify a loaded recording in place.
    public MouseSequence Offset(int x, int y) => new(_clicks.Select(click => click with { X = checked(click.X + x), Y = checked(click.Y + y) }));
}

/// <summary>Accept timestamped button-down events. The native recorder supplies the clock; unit tests supply numbers.</summary>
public sealed class MouseSequenceBuilder
{
    private readonly List<MouseClick> _clicks = [];
    private long _lastMilliseconds;
    public int Count => _clicks.Count;
    public void Add(ClickButton button, Point position, long elapsedMilliseconds)
    {
        if (elapsedMilliseconds < _lastMilliseconds || elapsedMilliseconds > MouseSequence.MaximumDurationMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds), "Recording timestamps must increase within one hour.");
        if (!Enum.IsDefined(button)) throw new ArgumentOutOfRangeException(nameof(button));
        if (_clicks.Count >= MouseSequence.MaximumClicks) throw new InvalidOperationException("Recording click limit reached.");
        _clicks.Add(new(position.X, position.Y, button, checked((int)(elapsedMilliseconds - _lastMilliseconds))));
        _lastMilliseconds = elapsedMilliseconds;
    }
    public MouseSequence Build() => new(_clicks);
}

public static class MouseTiming
{
    /// <summary>Scale pauses only. Coordinates and click order are never changed.</summary>
    public static TimeSpan ScalePause(int milliseconds, double speed)
    {
        if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        if (!double.IsFinite(speed) || speed < 0.1 || speed > 10) throw new ArgumentOutOfRangeException(nameof(speed), "Speed must be between 0.1 and 10.");
        return TimeSpan.FromMilliseconds(milliseconds / speed);
    }
    public static bool IsOnDisplay(Point point, IEnumerable<Rectangle> displays)
    {
        ArgumentNullException.ThrowIfNull(displays);
        return displays.Any(display => display.Contains(point));
    }
    /// <summary>Translate a physical virtual-desktop coordinate to SendInput's inclusive 0..65535 range.</summary>
    public static Point Normalize(Point point, Rectangle desktop)
    {
        if (desktop.Width < 2 || desktop.Height < 2 || !desktop.Contains(point)) throw new ArgumentOutOfRangeException(nameof(point), "Click must be inside the current virtual desktop.");
        return new((int)Math.Round((point.X - (double)desktop.Left) * 65535 / (desktop.Width - 1)),
            (int)Math.Round((point.Y - (double)desktop.Top) * 65535 / (desktop.Height - 1)));
    }
}
