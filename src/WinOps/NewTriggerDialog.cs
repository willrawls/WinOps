namespace WinOps;

public sealed class NewTriggerDialog : Form
{
    private readonly string _directory;
    private readonly TriggerKind _kind;
    private readonly Action<IReadOnlyList<Binding>> _validate;
    private readonly Action<Exception>? _reportError;
    private readonly DialogPreferences _preferences;
    private readonly string _initialTemplate;
    private readonly ToolTip _tooltips = new();
    private readonly CheckBox _ctrl = new() { Text = "Ctrl", AutoSize = true, Checked = true };
    private readonly CheckBox _shift = new() { Text = "Shift", AutoSize = true };
    private readonly CheckBox _alt = new() { Text = "Alt", AutoSize = true, Checked = true };
    private readonly CheckBox _win = new() { Text = "Win", AutoSize = true };
    private readonly ComboBox _key = new() { Name = "Key", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly ComboBox _mouse = new() { Name = "MouseButton", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly TextBox _path = new() { Name = "WatchPath", Dock = DockStyle.Fill };
    private readonly ComboBox _action = new() { Name = "Action", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly TextBox _name = new() { Name = "NewActionName", Dock = DockStyle.Fill };
    private readonly ComboBox _template = new() { Name = "TemplatePath", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly GroupBox _newAction = new() { Text = "New Action", Dock = DockStyle.Fill, AutoSize = true };
    private readonly Label _preview = new() { AutoSize = true, MaximumSize = new Size(590, 0), Padding = new Padding(0, 6, 0, 6) };
    public string? CreatedActionPath { get; private set; }

    public NewTriggerDialog(string directory, TriggerKind kind, Action<IReadOnlyList<Binding>> validate, Action<Exception>? reportError = null)
    {
        _directory = directory; _kind = kind; _validate = validate; _reportError = reportError;
        _preferences = new DialogPreferences(directory, reportError);
        var preferredDirectory = _preferences.CurrentDirectory();
        Text = "New " + DisplayName(kind) + " — WinOps";
        Name = "NewTriggerDialog";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(Math.Min(1000, area.Width - 40), Math.Min(580, area.Height - 40));
        ClientSize = new Size(Math.Min(1200, area.Width - 80), Math.Min(740, area.Height - 100));
        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(outer);
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, AutoScroll = true };
        outer.Controls.Add(table, 0, 0);
        table.Controls.Add(new Label { Text = "Choose a trigger and an existing action, or create an action from a C# template.", AutoSize = true, MaximumSize = new Size(640, 0) });
        if (kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse)
        {
            var modifiers = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            modifiers.Controls.AddRange([_ctrl, _shift, _alt, _win]);
            table.Controls.Add(modifiers);
            var keys = Enumerable.Range('A', 26).Select(i => ((char)i).ToString())
                .Concat(Enumerable.Range(0, 10).Select(i => i.ToString()))
                .Concat(Enumerable.Range(1, 24).Where(i => i != 12).Select(i => "F" + i))
                .Concat(new[] { "Equals", "Minus", "Space", "Tab", "Enter", "Escape", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown", "Left", "Right", "Up", "Down", "Comma", "Period", "Slash", "Backslash", "Semicolon", "Quote", "Backtick", "LeftBracket", "RightBracket" })
                .Concat(Enumerable.Range(0, 10).Select(i => "Numpad" + i));
            if (kind == TriggerKind.HotkeyMouse) _key.Items.Add("(No held key)");
            _key.Items.AddRange(keys.Cast<object>().ToArray());
            _key.SelectedIndex = 0;
            table.Controls.Add(Row(kind == TriggerKind.Hotkey ? "Key" : "Held key (optional)", _key));
            if (kind == TriggerKind.HotkeyMouse)
            {
                _mouse.Items.AddRange(MouseGesture.Buttons); _mouse.SelectedIndex = 0;
                table.Controls.Add(Row("Mouse button", _mouse));
            }
        }
        else
        {
            _path.Text = kind == TriggerKind.WatchFolder ? preferredDirectory : Path.TrimEndingDirectorySeparator(preferredDirectory) + Path.DirectorySeparatorChar;
            var browse = new Button { Text = "Browse…", AutoSize = true };
            browse.Click += (_, _) => BrowseWatch();
            table.Controls.Add(Row(kind == TriggerKind.WatchFolder ? "Folder path" : "Full file path", _path, browse));
            table.Controls.Add(new Label { AutoSize = true, Text = kind == TriggerKind.WatchFolder ? "Watches immediate children; subfolders are not recursive." : "Watches changes, replacement, deletion, and recreation of this file." });
        }
        table.Controls.Add(_preview);
        _action.Items.AddRange(Directory.GetFiles(Path.Combine(directory, "Actions"), "*.cs").Select(Path.GetFileNameWithoutExtension).Order().Cast<object>().ToArray());
        _action.Items.Add("New Action…");
        _action.SelectedIndex = 0;
        table.Controls.Add(Row("Action", _action));
        var newFields = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Padding = new Padding(8) };
        newFields.Controls.Add(Row("Action name", _name));
        var browseTemplate = new Button { Text = "Browse…", AutoSize = true };
        browseTemplate.Click += (_, _) =>
        {
            using var chooser = new OpenFileDialog { Filter = "C# template (*.cs)|*.cs|All files (*.*)|*.*", InitialDirectory = _preferences.CurrentDirectory() };
            if (chooser.ShowDialog(this) == DialogResult.OK) { _template.Text = chooser.FileName; RememberDirectory(Path.GetDirectoryName(chooser.FileName)!); }
        };
        var templates = Path.Combine(directory, "Templates");
        if (Directory.Exists(templates)) foreach (var file in Directory.GetFiles(templates, "*.cs").Order()) _template.Items.Add(file);
        _initialTemplate = Path.Combine(directory, "Templates", kind == TriggerKind.HotkeyMouse ? "Mouse.cs" : kind == TriggerKind.Hotkey ? "Keyboard.cs" : "FileSystem.cs");
        _template.Text = _initialTemplate;
        newFields.Controls.Add(Row("Template .cs path", _template, browseTemplate));
        newFields.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(600, 0), Text = "Type a full template path or browse. WinOps copies it into Actions, renames the class, and compiles it before saving." });
        _newAction.Controls.Add(newFields); table.Controls.Add(_newAction);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var save = new Button { Text = "Create", Name = "CreateTrigger", AutoSize = true };
        save.Click += (_, _) => Save(); buttons.Controls.AddRange([cancel, save]); outer.Controls.Add(buttons, 0, 1);
        AcceptButton = save; CancelButton = cancel;
        _action.SelectedIndexChanged += (_, _) => UpdateNewAction();
        foreach (var box in new[] { _ctrl, _shift, _alt, _win }) box.CheckedChanged += (_, _) => UpdatePreview();
        _key.SelectedIndexChanged += (_, _) => UpdatePreview();
        _mouse.SelectedIndexChanged += (_, _) => UpdatePreview();
        _path.TextChanged += (_, _) => UpdatePreview();
        _template.TextChanged += (_, _) => _tooltips.SetToolTip(_template, _template.Text);
        SizeChanged += (_, _) => _preview.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 64), 0);
        _preview.MaximumSize = new Size(ClientSize.Width - 64, 0);
        _tooltips.SetToolTip(_template, _template.Text);
        UpdateNewAction(); UpdatePreview();
    }

    public static string DisplayName(TriggerKind kind) => kind switch
    {
        TriggerKind.HotkeyMouse => "Hotkey+Mouse", TriggerKind.WatchFolder => "Watch Folder", TriggerKind.WatchFile => "Watch File", _ => "Hotkey"
    };

    private static Control Row(string label, Control field, Control? button = null)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = button == null ? 2 : 3, Margin = new Padding(0, 8, 0, 8) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (button != null) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }); row.Controls.Add(field);
        if (button != null) row.Controls.Add(button);
        return row;
    }

    private void UpdateNewAction() => _newAction.Enabled = _action.SelectedIndex == _action.Items.Count - 1;
    private string GestureText()
    {
        var parts = new List<string>();
        if (_ctrl.Checked) parts.Add("Ctrl"); if (_shift.Checked) parts.Add("Shift");
        if (_alt.Checked) parts.Add("Alt"); if (_win.Checked) parts.Add("Win");
        if (_key.SelectedItem is string key && key != "(No held key)") parts.Add(key);
        if (_kind == TriggerKind.HotkeyMouse) parts.Add((string)_mouse.SelectedItem!);
        return string.Join('+', parts);
    }
    private void UpdatePreview()
    {
        _preview.Text = _kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse ? "Trigger: " + GestureText() : "Trigger: " + _path.Text;
        _tooltips.SetToolTip(_path, _path.Text);
    }
    private void BrowseWatch()
    {
        if (_kind == TriggerKind.WatchFolder)
        {
            var typed = Environment.ExpandEnvironmentVariables(_path.Text.Trim().Trim('"'));
            using var browser = new FolderBrowserDialog { Description = "Choose the folder to watch", UseDescriptionForTitle = true, InitialDirectory = Directory.Exists(typed) ? typed : _preferences.CurrentDirectory() };
            if (browser.ShowDialog(this) == DialogResult.OK) { _path.Text = browser.SelectedPath; RememberDirectory(browser.SelectedPath); }
        }
        else
        {
            using var browser = new OpenFileDialog { Title = "Choose the file to watch", Filter = "All files (*.*)|*.*", InitialDirectory = _preferences.CurrentDirectory() };
            if (browser.ShowDialog(this) == DialogResult.OK) { _path.Text = browser.FileName; RememberDirectory(Path.GetDirectoryName(browser.FileName)!); }
        }
    }
    private void Save()
    {
        try
        {
            var newAction = _newAction.Enabled;
            var name = newAction ? _name.Text.Trim() : (string)_action.SelectedItem!;
            var prefix = _kind switch { TriggerKind.HotkeyMouse => "HotkeyMouse:", TriggerKind.WatchFolder => "WatchFolder:", TriggerKind.WatchFile => "WatchFile:", _ => "" };
            var trigger = _kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse ? GestureText() : _path.Text.Trim().Trim('"');
            var binding = Configuration.Parse(prefix + trigger + "=" + name).Single();
            CreatedActionPath = NewTriggerService.Add(_directory, binding, newAction ? name : null,
                newAction ? Environment.ExpandEnvironmentVariables(_template.Text.Trim().Trim('"')) : null, _validate);
            if (_kind is TriggerKind.WatchFolder or TriggerKind.WatchFile)
                RememberDirectory(_kind == TriggerKind.WatchFolder ? binding.Path! : Path.GetDirectoryName(binding.Path!)!);
            else if (newAction && !_template.Text.Equals(_initialTemplate, StringComparison.OrdinalIgnoreCase))
                RememberDirectory(Path.GetDirectoryName(Path.GetFullPath(Environment.ExpandEnvironmentVariables(_template.Text.Trim().Trim('"'))))!);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { _reportError?.Invoke(ex); MessageBox.Show(this, ex.Message, "Cannot create trigger", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void RememberDirectory(string path)
    {
        try { _preferences.RememberDirectory(path); }
        catch (Exception ex) { _reportError?.Invoke(ex); MessageBox.Show(this, "Could not remember this directory: " + ex.Message, "WinOps", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tooltips.Dispose();
        base.Dispose(disposing);
    }
}
