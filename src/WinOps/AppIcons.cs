// Loads independent icon copies from embedded resources so tray/dialog lifetimes do not depend on an open resource stream.
namespace WinOps;

public static class AppIcons
{
    public static Icon Enabled { get; } = Load("WinOps.ico");
    public static Icon Stopped { get; } = Load("WinOpsStopped.ico");
    public static Icon Warning { get; } = Load("WinOpsWarning.ico");

    private static Icon Load(string name)
    {
        using var stream = typeof(AppIcons).Assembly.GetManifestResourceStream("WinOps.Assets." + name)
            ?? throw new InvalidOperationException($"Missing application icon: {name}");
        using var original = new Icon(stream, new Size(32, 32));
        return (Icon)original.Clone();
    }
}
