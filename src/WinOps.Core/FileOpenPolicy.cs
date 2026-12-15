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
            return MarkdownFallback(path, findApplication);
        }
        return new(findApplication("notepad++.exe") ?? "notepad.exe", path, false);
    }

    // A registry association can exist even when its handler was removed. Only the desktop
    // adapter interprets OS exceptions; tests supply a deterministic failure predicate and launcher.
    public static void Open(string path, bool directory, Func<string, string?> findApplication,
        Func<string, bool> hasAssociation, Action<FileOpenPlan> launch, Func<Exception, bool> unavailable,
        Action<string>? warning = null)
    {
        var plan = Resolve(path, directory, findApplication, hasAssociation);
        try { launch(plan); }
        catch (Exception ex) when (!directory && plan.UseShell &&
            Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase) && unavailable(ex))
        {
            // Access denial and unrelated launch failures propagate; never retry them as an association failure.
            warning?.Invoke("Registered Markdown handler is unavailable; opening with the fallback editor.");
            launch(MarkdownFallback(path, findApplication));
        }
    }

    public static FileOpenPlan MarkdownFallback(string path, Func<string, string?> findApplication)
        => new(findApplication("MarkText.exe") ?? findApplication("notepad++.exe") ?? "notepad.exe", path, false);

    // ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND, ERROR_NO_ASSOCIATION,
    // CO_E_APPNOTFOUND and REGDB_E_CLASSNOTREG. Numeric classification is pure and portable.
    public static bool IsUnavailableAssociation(int code)
        => code is 2 or 3 or 1155 or unchecked((int)0x800401F5) or unchecked((int)0x80040154);

    public static bool IsEditor(string program)
        => Path.GetFileNameWithoutExtension(program).Equals("notepad", StringComparison.OrdinalIgnoreCase)
        || Path.GetFileNameWithoutExtension(program).Equals("notepad++", StringComparison.OrdinalIgnoreCase);
}
