using System.Text.Json;
using WinOps;

internal static partial class Program
{
    private static void SidebarChecks()
    {
        Test("Sidebar starts with Actions expanded", () =>
        { Equal(new SidebarState().ActionsExpanded, true); Equal(new SidebarState().TemplatesExpanded, false); });
        Test("Sidebar restores persisted states for every expandable node", () =>
        {
            var saved = new SidebarState(false, true, false, false);
            Equal(JsonSerializer.Deserialize<SidebarState>(JsonSerializer.Serialize(saved))!.Normalize(), saved);
            Equal(JsonSerializer.Deserialize<SidebarState>("{}")!.Normalize(), new SidebarState());
        });
        Test("Sidebar normalization opens Actions if both principal nodes were collapsed", () =>
        { var state = new SidebarState(false, false, false, false).Normalize(); Equal(state.ActionsExpanded, true); Equal(state.CSharpExpanded, false); });
        Test("Collapsing the last main branch opens the other", () =>
        {
            var state = new SidebarState().Toggle("Actions"); Equal(state.ActionsExpanded, false); Equal(state.TemplatesExpanded, true);
            state = state.Toggle("Templates"); Equal(state.ActionsExpanded, true); Equal(state.TemplatesExpanded, false);
        });
        Test("Both main branches can be expanded without losing nested states", () =>
        {
            var state = new SidebarState().Toggle("Templates").Toggle("C#").Toggle("Settings");
            Equal(state.ActionsExpanded, true); Equal(state.TemplatesExpanded, true); Equal(state.CSharpExpanded, false); Equal(state.SettingsExpanded, false);
            Throws<ArgumentException>(() => state.Toggle("Unknown"));
        });
    }
}
