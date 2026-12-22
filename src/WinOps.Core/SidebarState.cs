namespace WinOps;

/// <summary>Persisted navigation preferences, independent of Windows controls and disk access.</summary>
public sealed record SidebarState(bool ActionsExpanded = true, bool TemplatesExpanded = false,
    bool CSharpExpanded = true, bool SettingsExpanded = true)
{
    // Old/corrupt settings must never leave both useful navigation branches hidden.
    public SidebarState Normalize() => ActionsExpanded || TemplatesExpanded ? this : this with { ActionsExpanded = true };

    public SidebarState Toggle(string node) => (node switch
    {
        "Actions" => this with { ActionsExpanded = !ActionsExpanded, TemplatesExpanded = TemplatesExpanded || ActionsExpanded },
        "Templates" => this with { TemplatesExpanded = !TemplatesExpanded, ActionsExpanded = ActionsExpanded || TemplatesExpanded },
        "C#" => this with { CSharpExpanded = !CSharpExpanded },
        "Settings" => this with { SettingsExpanded = !SettingsExpanded },
        _ => throw new ArgumentException("Unknown sidebar node: " + node)
    }).Normalize();
}
