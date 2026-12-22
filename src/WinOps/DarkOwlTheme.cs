using System.Runtime.InteropServices;

namespace WinOps;

/// <summary>Dark Owl palette, shared by the workspace and its editors. No OS theme setting changes.</summary>
public static class DarkOwlTheme
{
    public static readonly Color Background = ColorTranslator.FromHtml("#011627");
    public static readonly Color Surface = ColorTranslator.FromHtml("#0b1f2f");
    public static readonly Color Input = ColorTranslator.FromHtml("#1d303f");
    public static readonly Color Foreground = ColorTranslator.FromHtml("#d3d3d3");
    public static readonly Color Selection = ColorTranslator.FromHtml("#272b3d");
    public static readonly Color Accent = ColorTranslator.FromHtml("#67beff");
    public static readonly Color Error = ColorTranslator.FromHtml("#ff5f70");

    public static void Apply(Control control)
    {
        control.BackColor = control is TextBoxBase or ComboBox or NumericUpDown ? Input : Background;
        control.ForeColor = Foreground;
        if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Input;
            button.FlatAppearance.MouseOverBackColor = Input; button.FlatAppearance.MouseDownBackColor = Selection;
            button.BackColor = Equals(button.Tag, "Selected") ? Selection : Surface;
            if (Equals(button.Tag, "Selected")) button.ForeColor = Accent;
        }
        if (control is CheckBox check)
        {
            check.UseVisualStyleBackColor = false;
            if (check.Appearance == Appearance.Button)
            {
                check.FlatStyle = FlatStyle.Flat; check.FlatAppearance.BorderColor = Input;
                check.BackColor = check.Checked ? Selection : Surface; check.ForeColor = check.Checked ? Accent : Foreground;
            }
        }
        if (control is DataGridView grid)
        {
            grid.EnableHeadersVisualStyles = false; grid.BackgroundColor = Background; grid.GridColor = Input;
            grid.BorderStyle = BorderStyle.None;
            grid.DefaultCellStyle.BackColor = Surface; grid.DefaultCellStyle.ForeColor = Foreground;
            grid.DefaultCellStyle.SelectionBackColor = Selection; grid.DefaultCellStyle.SelectionForeColor = Accent;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Input; grid.ColumnHeadersDefaultCellStyle.ForeColor = Foreground;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        }
        if (control is ToolStrip strip)
        {
            strip.Renderer = new ToolStripProfessionalRenderer(new OwlColors()) { RoundedEdges = false };
            foreach (ToolStripItem item in strip.Items)
            {
                item.BackColor = Background; item.ForeColor = Foreground;
                if (item is ToolStripDropDownItem child) Apply(child.DropDown);
            }
        }
        foreach (Control child in control.Controls) Apply(child);
        if (control is Form form)
        {
            form.HandleCreated -= DarkTitle; form.HandleCreated += DarkTitle;
            if (form.IsHandleCreated) DarkTitle(form, EventArgs.Empty);
        }
    }
    private static void DarkTitle(object? sender, EventArgs args)
    {
        if (sender is not Form form) return;
        try { var value = 1; DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)); }
        catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    private sealed class OwlColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Background;
        public override Color ImageMarginGradientBegin => Background;
        public override Color ImageMarginGradientMiddle => Background;
        public override Color ImageMarginGradientEnd => Background;
        public override Color MenuItemSelected => Selection;
        public override Color MenuItemBorder => Accent;
        public override Color MenuBorder => Input;
        public override Color MenuItemSelectedGradientBegin => Selection;
        public override Color MenuItemSelectedGradientEnd => Selection;
        public override Color MenuItemPressedGradientBegin => Input;
        public override Color MenuItemPressedGradientEnd => Input;
    }
}
