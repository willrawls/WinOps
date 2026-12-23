// Main workspace. All execution is delegated to the tray host so Stop, input prompts and error
// handling remain identical whether the user runs an action from this window or the tray menu.
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace WinOps;

public sealed class WorkspaceWindow : Form
{
    private readonly string _directory;
    private readonly Action<string> _open, _run;
    private readonly Action<TriggerKind> _create;
    private readonly Action _reload, _toggle;
    private readonly Action<string> _warning;
    private readonly Action<string, ConfigurationRow, Binding> _saveBinding;
    private readonly Action _clearLog;
    private readonly Action<string> _copyLogItem;
    private readonly Func<Binding, int?, KeyAvailability>? _checkBinding;
    private bool _bindingEditorOpen;
    private readonly FlowLayoutPanel _sidebar = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8) };
    private readonly FlowLayoutPanel _content = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(26) };
    private readonly Button _enabled = new() { AutoSize = true };
    // Keep one popup alive for the workspace lifetime. WinForms' modal menu filter still uses
    // the menu after Closed fires, so disposing inside that event can terminate its message loop.
    private readonly ContextMenuStrip _popupMenu = new();
    private SidebarState _state;
    private IReadOnlyList<ActionMetadata> _actions = [];
    private IReadOnlyList<Binding> _bindings = [];
    private string _selection = "Actions", _selectedName = "";
    private bool _isEnabled;
    private bool _exiting;
    private string StatePath => Path.Combine(_directory, "WinOps.workspace.json");

    public WorkspaceWindow(string directory, Action<string> open, Action<string> run,
        Action<TriggerKind> create, Action reload, Action toggle, Action<string> warning, Action<string, ConfigurationRow, Binding>? saveBinding = null,
        Action? clearLog = null, Action<string>? copyLogItem = null, Func<Binding, int?, KeyAvailability>? checkBinding = null)
    {
        (_directory, _open, _run, _create, _reload, _toggle, _warning) = (directory, open, run, create, reload, toggle, warning);
        _saveBinding = saveBinding ?? ((_, _, _) => throw new InvalidOperationException("This workspace is not connected to a configuration editor."));
        _clearLog = clearLog ?? (() => throw new InvalidOperationException("This workspace is not connected to the log writer."));
        _copyLogItem = copyLogItem ?? Clipboard.SetText;
        _checkBinding = checkBinding;
        _state = LoadState();
        Text = "Will’s WinOps"; Icon = AppIcons.Enabled;
        Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(1120, 760); MinimumSize = new Size(820, 560);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(18, 10, 18, 10) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label { Text = "☀  Will’s WinOps", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Anchor = AnchorStyles.Left });
        header.Controls.Add(_enabled); _enabled.Click += (_, _) => _toggle();
        layout.Controls.Add(header, 0, 0); layout.SetColumnSpan(header, 2);
        layout.Controls.Add(_sidebar, 0, 1); layout.Controls.Add(_content, 1, 1); Controls.Add(layout);
        _sidebar.BackColor = SystemColors.Control; _content.BackColor = SystemColors.Window;
        // Closing the workspace leaves global actions running in the tray; Exit is still explicit.
        FormClosing += (_, e) => { if (!_exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        _content.SizeChanged += (_, _) => ResizeContent();
        BuildSidebar(); ShowSelection();
        DarkOwlTheme.Apply(this);
    }

    public void RefreshWorkspace(IEnumerable<ActionMetadata> actions, IReadOnlyList<Binding> bindings, bool enabled)
    {
        _actions = actions.OrderBy(a => a.Name, StringComparer.Ordinal).ToArray(); _bindings = bindings; _isEnabled = enabled;
        _enabled.Text = enabled ? "✓ Enabled" : "Stopped";
        if (!_bindingEditorOpen) { BuildSidebar(); ShowSelection(); }
    }

    public void OpenWorkspace()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        // A hidden launcher can override the first native ShowWindow call even after WinForms
        // records Visible=true. Always issue an explicit native show on this user-initiated path.
        ShowWindow(Handle, 5); // SW_SHOW preserves a maximized window.
        if (!IsWindowVisible(Handle)) ShowWindow(Handle, 5); // Consume any first-call STARTUPINFO override.
        if (!IsWindowVisible(Handle)) throw new InvalidOperationException("Windows did not make the WinOps workspace visible.");
        if (!Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(Bounds)))
        {
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
            Bounds = WindowGeometry.FitInWorkArea(Bounds, area);
        }
        BringToFront(); Activate();
    }

    public bool NativeVisible => IsHandleCreated && IsWindowVisible(Handle);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);

    public void Shutdown() { _exiting = true; Close(); }

    private SidebarState LoadState()
    {
        try { return (File.Exists(StatePath) ? JsonSerializer.Deserialize<SidebarState>(File.ReadAllText(StatePath)) : null)?.Normalize() ?? new(); }
        catch (Exception ex) { _warning("Could not read sidebar preferences: " + ex.Message); return new(); }
    }

    private void ToggleNode(string node)
    {
        _state = _state.Toggle(node);
        SaveState(); BuildSidebar();
    }
    private void SaveState()
    {
        try
        {
            File.WriteAllText(StatePath + ".tmp", JsonSerializer.Serialize(_state), new System.Text.UTF8Encoding(false));
            File.Move(StatePath + ".tmp", StatePath, overwrite: true);
        }
        catch (Exception ex) { _warning("Could not save sidebar preferences: " + ex.Message); }
    }

    private static string LabelFor(string name) => Regex.Replace(name, "(?<!^)([A-Z])", " $1");
    private Button Nav(string label, Action click, int indent = 0, bool selected = false)
    {
        var button = new Button { Text = label, AccessibleName = label, Name = Regex.Replace(label, "[^A-Za-z0-9]", ""), Width = 250 - indent, AutoSize = false,
            Height = Math.Max(34, TextRenderer.MeasureText(label, Font, new Size(220 - indent, 0), TextFormatFlags.WordBreak).Height + 12),
            Margin = new Padding(indent, 1, 0, 1), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
            BackColor = selected ? SystemColors.Highlight : SystemColors.Control,
            ForeColor = selected ? SystemColors.HighlightText : SystemColors.ControlText, Tag = selected ? "Selected" : null };
        button.FlatAppearance.BorderSize = 0; button.Click += (_, _) => click(); return button;
    }

    private void Heading(string name, bool expanded, Action? add = null, Action<Control>? more = null, int indent = 0)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(indent, 7, 0, 0) };
        var title = Nav((expanded ? "▾ " : "▸ ") + name, () => ToggleNode(name)); title.Width = add == null ? 250 - indent : 178;
        title.Name = "Sidebar" + name; title.Font = new Font(Font, FontStyle.Bold); row.Controls.Add(title);
        if (more != null)
        {
            var options = new Button { Text = "…", Name = "Options" + name, AccessibleName = name + " options", Width = 32, Height = 34 };
            options.Click += (_, _) => more(options); row.Controls.Add(options);
        }
        if (add != null)
        {
            var plus = new Button { Text = "+", AccessibleName = "New " + name.TrimEnd('s'), Width = 32, Height = 34 };
            plus.Click += (_, _) => add(); row.Controls.Add(plus);
        }
        _sidebar.Controls.Add(row);
    }

    private void BuildSidebar()
    {
        _sidebar.SuspendLayout();
        while (_sidebar.Controls.Count > 0) { var old = _sidebar.Controls[0]; _sidebar.Controls.Remove(old); old.Dispose(); }
        Heading("Actions", _state.ActionsExpanded, ShowNewMenu, control => Popup(control, ("Configuration", () => Select("Configuration")), ("Open actions folder", () => _open(Path.Combine(_directory, "Actions"))), ("Reload actions", _reload)));
        if (_state.ActionsExpanded)
            foreach (var action in _actions) _sidebar.Controls.Add(Nav(LabelFor(action.Name), () => Select("Action", action.Name), 14, _selection == "Action" && _selectedName == action.Name));
        Heading("Templates", _state.TemplatesExpanded, NewTemplate, control => Popup(control, ("Open templates folder", () => _open(Path.Combine(_directory, "Templates")))));
        if (_state.TemplatesExpanded)
        {
            Heading("C#", _state.CSharpExpanded, indent: 12);
            if (_state.CSharpExpanded)
                foreach (var file in TemplateFiles()) _sidebar.Controls.Add(Nav(Path.GetFileName(file), () => Select("Template", file), 28, _selection == "Template" && _selectedName == file));
        }
        Heading("Settings", _state.SettingsExpanded);
        if (_state.SettingsExpanded)
        {
            _sidebar.Controls.Add(Nav("Preferences", () => Select("Settings"), 14, _selection == "Settings"));
            _sidebar.Controls.Add(Nav("Log", () => Select("Log"), 14, _selection == "Log"));
            _sidebar.Controls.Add(Nav("Configuration", () => Select("Configuration"), 14, _selection == "Configuration"));
            _sidebar.Controls.Add(Nav("Help", () => _open(Path.Combine(_directory, "README.md")), 14));
        }
        DarkOwlTheme.Apply(_sidebar); _sidebar.ResumeLayout();
    }

    private string[] TemplateFiles()
    {
        var folder = Path.Combine(_directory, "Templates");
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).ToArray() : []; }
        catch (Exception ex) { _warning("Could not list templates: " + ex.Message); return []; }
    }

    private void Select(string selection, string name = "") { _selection = selection; _selectedName = name; BuildSidebar(); ShowSelection(); }
    private void AddText(string text, bool heading = false)
    {
        _content.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(650, 0),
            Margin = new Padding(0, 0, 0, 18), Font = heading ? new Font(Font.FontFamily, 20, FontStyle.Bold) : Font });
    }
    private void Command(string label, Action action, bool enabled = true)
    {
        var button = new Button { Text = label, AutoSize = true, MinimumSize = new Size(130, 38), Enabled = enabled, Margin = new Padding(0, 0, 8, 10) };
        button.Click += (_, _) => action(); _content.Controls.Add(button);
    }
    private void ShowSelection()
    {
        _content.SuspendLayout();
        while (_content.Controls.Count > 0) { var old = _content.Controls[0]; _content.Controls.Remove(old); old.Dispose(); }
        if (_selection == "Action" && _actions.FirstOrDefault(a => a.Name == _selectedName) is { } action)
        {
            AddText(LabelFor(action.Name), true); AddText(action.Description);
            AddText(string.Join(Environment.NewLine, _bindings.Where(b => b.ActionName == action.Name).Select(b => b.HasTrigger ? b.Text : "Manual only").DefaultIfEmpty("Manual only")));
            Command("Run", () => _run(action.Name), _isEnabled);
            Command("Edit action", () => _open(Path.Combine(_directory, "Actions", action.Name + ".cs")));
            Command("New trigger…", ShowNewMenu);
        }
        else if (_selection == "Template")
        {
            AddText(Path.GetFileName(_selectedName), true); AddText("Templates → C#");
            Command("Edit template", () => _open(_selectedName)); Command("New action…", ShowNewMenu);
        }
        else if (_selection == "Configuration") ShowConfiguration();
        else if (_selection == "Log") ShowLog();
        else if (_selection == "Settings")
        {
            AddText("Settings", true); Command(_isEnabled ? "Stop actions" : "Enable actions", _toggle);
            Command((File.Exists(StartupShortcut.ShortcutPath) ? "✓ " : "") + "Run at login", () =>
            {
                try { if (File.Exists(StartupShortcut.ShortcutPath)) StartupShortcut.Uninstall(); else StartupShortcut.Install(); ShowSelection(); }
                catch (Exception ex) { _warning("Could not change startup setting: " + ex.Message); MessageBox.Show(this, ex.Message, "WinOps startup setting", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            });
            Command("Reload now", _reload); Command("Open documentation", () => _open(Path.Combine(_directory, "README.md")));
            AddText("Closing this window keeps WinOps running in the tray. Sidebar expansion is remembered automatically.");
        }
        else
        {
            AddText("Actions", true); AddText("Select an action in the sidebar to run it or edit its source.");
            Command("New action…", ShowNewMenu); Command("Open configuration", () => Select("Configuration"));
        }
        DarkOwlTheme.Apply(_content); ResizeContent(); _content.ResumeLayout();
    }
    private void ShowConfiguration()
    {
        AddText("Configuration", true); AddText("Double-click a row to edit its trigger, action and parameters.");
        Command("Open in editor", () => _open(Path.Combine(_directory, "WinOps.config"))); Command("Reload now", _reload);
        try
        {
            var snapshot = File.ReadAllText(Path.Combine(_directory, "WinOps.config"));
            var grid = new DataGridView { Name = "ConfigurationTable", ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, Width = 650, Height = 420 };
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Trigger", HeaderText = "Trigger", FillWeight = 40, MinimumWidth = 160, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "Action", FillWeight = 60, MinimumWidth = 230, SortMode = DataGridViewColumnSortMode.NotSortable });
            foreach (var row in ConfigurationDocument.Rows(snapshot))
            {
                var index = grid.Rows.Add(row.Trigger, row.Action); grid.Rows[index].Tag = row;
                if (row.Error != null) { grid.Rows[index].DefaultCellStyle.ForeColor = DarkOwlTheme.Error; foreach (DataGridViewCell cell in grid.Rows[index].Cells) cell.ToolTipText = row.Error; }
            }
            grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Tag is not ConfigurationRow row) return;
                _bindingEditorOpen = true;
                try
                {
                    using var editor = new BindingEditorDialog(_directory, row, _actions, replacement => _saveBinding(snapshot, row, replacement), availability: _checkBinding == null ? null : candidate => _checkBinding(candidate, row.Line));
                    editor.ShowDialog(this);
                }
                finally
                {
                    _bindingEditorOpen = false;
                    // Do not dispose the grid in the middle of its own double-click message handling.
                    if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed) { BuildSidebar(); ShowSelection(); } }));
                }
            };
            _content.Controls.Add(grid);
        }
        catch (Exception ex) { AddText("Could not read configuration: " + ex.Message); }
    }
    private void ShowLog()
    {
        AddText("Log", true);
        var path = Path.Combine(_directory, "WinOps.log"); LogEntry? selected = null;
        var toolbar = new FlowLayoutPanel { Name = "LogToolbar", Width = 650, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
        var grid = new DataGridView { Name = "LogTable", Width = 650, Height = 210, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        foreach (var column in new[] { ("Date/Time", 35f), ("Command", 18f), ("Details", 70f) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = column.Item1, FillWeight = column.Item2, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns[0].MinimumWidth = 235; grid.Columns[1].MinimumWidth = 95;
        var details = new TextBox { Name = "LogEntryDetails", Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, Width = 650, Height = 280, Font = new Font("Consolas", 10), MaxLength = int.MaxValue };
        var feedback = new Label { Name = "LogFeedback", AutoSize = true, MaximumSize = new Size(650, 0) };
        var copy = new Button { Name = "CopyLogItem", Text = "Copy item", AutoSize = true, Enabled = false };
        void DisplaySelected()
        {
            selected = grid.CurrentRow?.Tag as LogEntry;
            details.Text = (selected?.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
            copy.Enabled = selected != null;
        }
        void Load()
        {
            selected = null; grid.Rows.Clear(); details.Clear(); copy.Enabled = false; feedback.Text = "";
            try
            {
                if (File.Exists(path))
                {
                    // Share with appends and rotation; the table holds a snapshot, not an open file.
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                    foreach (var entry in LogDocument.Parse(reader.ReadToEnd()))
                    {
                        var row = grid.Rows[grid.Rows.Add(entry.DisplayTime, entry.Command, entry.Details)];
                        row.Tag = entry; row.Cells[0].ToolTipText = entry.DateTime;
                    }
                }
                if (grid.Rows.Count > 0)
                { grid.CurrentCell = grid.Rows[^1].Cells[0]; grid.FirstDisplayedScrollingRowIndex = grid.Rows.Count - 1; }
                DisplaySelected();
            }
            catch (Exception ex) { feedback.Text = "Could not read log: " + ex.Message; }
        }
        grid.SelectionChanged += (_, _) => DisplaySelected();
        // SelectionChanged can run before CurrentRow moves to the new row. Refresh again once
        // the current cell is committed, for both mouse selection and keyboard navigation.
        grid.CurrentCellChanged += (_, _) => DisplaySelected();
        copy.Click += (_, _) =>
        {
            if (selected == null) return;
            try { _copyLogItem(selected.Text); feedback.Text = "Entry copied."; }
            catch (Exception ex) { feedback.Text = "Could not copy entry: " + ex.Message; _warning(feedback.Text); }
        };
        void Tool(string name, string text, Action click)
        { var button = new Button { Name = name, Text = text, AutoSize = true }; button.Click += (_, _) => click(); toolbar.Controls.Add(button); }
        Tool("OpenLog", "Open in editor", () => _open(path)); Tool("RefreshLog", "Refresh", Load);
        Tool("ClearLog", "Clear Log", () =>
        {
            try { _clearLog(); Load(); feedback.Text = "Log cleared."; }
            catch (Exception ex) { feedback.Text = "Could not clear log: " + ex.Message; _warning(feedback.Text); }
        });
        toolbar.Controls.Add(copy); _content.Controls.Add(toolbar); _content.Controls.Add(grid); _content.Controls.Add(details); _content.Controls.Add(feedback);
        Load();
    }
    private void ResizeContent()
    {
        var width = Math.Max(180, _content.ClientSize.Width - _content.Padding.Horizontal - 24);
        foreach (Control control in _content.Controls)
        { if (control is Label label) label.MaximumSize = new Size(width, 0); else if (control is TextBox or DataGridView || control.Name == "LogToolbar") control.Width = width; }
    }
    private void ShowNewMenu() => Popup(_content,
        ("Hotkey", () => _create(TriggerKind.Hotkey)), ("Hotkey + mouse", () => _create(TriggerKind.HotkeyMouse)),
        ("Watch folder", () => _create(TriggerKind.WatchFolder)), ("Watch file", () => _create(TriggerKind.WatchFile)));
    private void NewTemplate()
    {
        using var dialog = new Form { Text = "New C# template — WinOps", Font = Font, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(720, 240), MinimumSize = new Size(600, 260) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 5 };
        var name = new TextBox { Text = "MyTemplate.cs", Dock = DockStyle.Top };
        var template = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, DisplayMember = "Name" };
        foreach (var file in TemplateFiles()) template.Items.Add(new FileInfo(file));
        if (template.Items.Count > 0) template.SelectedIndex = 0;
        layout.Controls.Add(new Label { Text = "Template filename", AutoSize = true }); layout.Controls.Add(name);
        layout.Controls.Add(new Label { Text = "Copy from", AutoSize = true }); layout.Controls.Add(template);
        var save = new Button { Text = "Create and edit", AutoSize = true, Enabled = template.Items.Count > 0 };
        layout.Controls.Add(save); dialog.Controls.Add(layout); dialog.AcceptButton = save;
        save.Click += (_, _) =>
        {
            try
            {
                var identifier = Path.GetFileNameWithoutExtension(name.Text.Trim());
                if (!Regex.IsMatch(name.Text.Trim(), @"^[A-Za-z_][A-Za-z0-9_]*(\.cs)?$")) throw new ArgumentException("Enter a C# class name or .cs filename.");
                var source = (FileInfo)template.SelectedItem!;
                var path = Path.Combine(_directory, "Templates", identifier + ".cs");
                // CreateNew preserves existing templates even if another editor creates one concurrently.
                var renamed = NewTriggerService.RenameTemplate(File.ReadAllText(source.FullName), identifier);
                using (var output = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write), new System.Text.UTF8Encoding(false))) output.Write(renamed);
                _state = _state with { TemplatesExpanded = true, CSharpExpanded = true };
                SaveState(); dialog.DialogResult = DialogResult.OK; Select("Template", path); _open(path);
            }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Could not create template", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        DarkOwlTheme.Apply(dialog); dialog.ShowDialog(this);
    }
    private void Popup(Control anchor, params (string Label, Action Click)[] commands)
    {
        _popupMenu.Close();
        while (_popupMenu.Items.Count > 0)
        { var item = _popupMenu.Items[0]; _popupMenu.Items.Remove(item); item.Dispose(); }
        foreach (var command in commands) _popupMenu.Items.Add(command.Label, null, (_, _) => command.Click());
        DarkOwlTheme.Apply(_popupMenu);
        _popupMenu.Show(anchor, new Point(0, Math.Min(40, anchor.Height)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _popupMenu.Dispose();
        base.Dispose(disposing);
    }
}
