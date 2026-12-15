// Chooses a launch plan using supplied lookups; never opens a file or starts a process.
namespace WinOps;

public sealed record FileOpenPlan(string Program, string? Argument, bool UseShell);

public static class FileOpenPolicy
{
    public static FileOpenPlan Resolve(string path, bool directory, Func<string, string?> findApplication, Func<string, bool> hasAssociation)
    {
        if (directory) return new(path, null, true);
        if (Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
        {
            if (hasAssociation(".md")) return new(path, null, true);
            var markdown = findApplication("MarkText.exe");
            if (markdown != null) return new(markdown, path, false);
        }
        return new(findApplication("notepad++.exe") ?? "notepad.exe", path, false);
    }

    public static bool IsEditor(string program)
        => Path.GetFileNameWithoutExtension(program).Equals("notepad", StringComparison.OrdinalIgnoreCase)
        || Path.GetFileNameWithoutExtension(program).Equals("notepad++", StringComparison.OrdinalIgnoreCase);
}
