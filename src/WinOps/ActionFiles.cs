// Resolves the active action set and archive membership.
// Disabled files are ignored before parsing their bindings, so even malformed archived code cannot prevent startup.
namespace WinOps;

public static class ActionFiles
{
    // Only direct children of Actions are executable sources. Disabled contents are never read or compiled.
    // An active top-level file wins over an archived copy with the same action name.
    public static HashSet<string> DisabledNames(string directory, string? additionalActiveName = null)
    {
        var actions = Path.Combine(directory, "Actions");
        var disabled = Path.Combine(actions, "Disabled");
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!Directory.Exists(disabled)) return names;
        var active = Directory.GetFiles(actions, "*.cs").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);
        if (additionalActiveName != null) active.Add(additionalActiveName);
        foreach (var file in Directory.EnumerateFiles(disabled, "*.cs", new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive
        }))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!active.Contains(name)) names.Add(name);
        }
        return names;
    }

    // Remove archived-action lines before parsing, retaining the original config file unchanged.
    public static IReadOnlyList<Binding> ReadBindings(string directory, string content, string? additionalActiveName = null)
    {
        var disabled = DisabledNames(directory, additionalActiveName);
        if (disabled.Count == 0) return Configuration.Parse(content, validateWatchDuplicates: false);
        var lines = content.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('#') || line.StartsWith(';')) continue;
            // Match archived names even if their call arguments are malformed; archived lines are ignored.
            var equals = ActionCall.Separator(line);
            if (equals >= 0)
            {
                var name = line[(equals + 1)..].Split('(')[0].Trim();
                if (disabled.Contains(name)) lines[i] = "";
            }
        }
        // Blank inactive lines rather than removing them, preserving error line numbers.
        return Configuration.Parse(string.Join('\n', lines), validateWatchDuplicates: false);
    }
}
