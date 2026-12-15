// Renders the human-readable action catalog from successfully loaded metadata.
// It does not execute actions or re-read metadata getters while writing documentation.
using System.Text;

namespace WinOps;

public static class ActionDocumentation
{
    // Render through the same pure implementation exercised by the standalone unit suite.
    public static string Render(IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
        => ActionDocumentationRenderer.Render(actions, bindings);
    public static string Render(IEnumerable<ActionMetadata> actions, IReadOnlyList<Binding> bindings)
        => ActionDocumentationRenderer.Render(actions, bindings);

    // Avoid watcher churn when the text is unchanged; replace the destination atomically when it changes.
    public static void Write(string directory, IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
        => Write(directory, actions.Select(name => new ActionMetadata(name, "", ActionCategory.Common, ActionInputKind.None)), bindings);

    // Avoid watcher churn when the text is unchanged; replace the destination atomically when it changes.
    public static void Write(string directory, IEnumerable<ActionMetadata> actions, IReadOnlyList<Binding> bindings)
    {
        var path = Path.Combine(directory, "Actions.md");
        var content = Render(actions, bindings);
        if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == content) return;
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content, new UTF8Encoding(false));
        File.Move(temporary, path, true);
    }
}
