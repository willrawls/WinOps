// Reads template defaults through the real compiler and rewrites selected watch settings with Roslyn syntax nodes.
// String literals are escaped by Roslyn instead of interpolated into arbitrary source.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace WinOps;

public sealed record WatchCreationSettings(string Path, int Hours, int Minutes, int Seconds)
{
    public TimeSpan Interval => new(Hours, Minutes, Seconds);
}

public static class WatchTemplates
{
    // Compile a temporary renamed action to use the exact same validation as real actions.
    public static WatchSettings ReadDefaults(string templatePath)
    {
        var source = File.ReadAllText(templatePath, System.Text.Encoding.UTF8);
        source = NewTriggerService.RenameTemplate(source, "WatchTemplatePreview");
        using var compiled = new ActionCompiler().Compile("WatchTemplatePreview.cs", source);
        return compiled.Metadata.Watch ?? throw new FormatException("Choose a watch template implementing IWatchAction with WatchPath and WatchInterval properties.");
    }

    // Replace only watch-setting properties; preserve surrounding comments and the rest of the template.
    public static string Apply(string source, WatchCreationSettings settings)
    {
        if (settings.Hours is < 0 or > 999 || settings.Minutes is < 0 or > 59 || settings.Seconds is < 0 or > 59)
            throw new FormatException("Use 0–999 hours, 0–59 minutes, and 0–59 seconds.");
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var properties = root.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .Where(p => p.Identifier.ValueText is "WatchPath" or "WatchInterval").ToArray();
        if (properties.Length != 2) throw new FormatException("The watch template must declare one WatchPath and one WatchInterval property.");
        var literal = SyntaxFactory.Literal(settings.Path).ToString();
        return root.ReplaceNodes(properties, (original, _) =>
        {
            var declaration = original.Identifier.ValueText == "WatchPath"
                ? $"public string WatchPath => {literal};"
                : $"public System.TimeSpan WatchInterval => new System.TimeSpan({settings.Hours}, {settings.Minutes}, {settings.Seconds});";
            return ((PropertyDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(declaration)!).WithTriviaFrom(original);
        }).ToFullString();
    }
}
