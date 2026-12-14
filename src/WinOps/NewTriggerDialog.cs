namespace WinOps;

public sealed class NewTriggerDialog : Form
{
    private readonly string _directory;
    private readonly TriggerKind _kind;
    private readonly Action<IReadOnlyList<Binding>> _validate;
    private readonly Action<Exception>? _reportError;
    private readonly Func<Binding, KeyAvailability> _checkAvailability;
    private int _availabilityVersion;
    private readonly DialogPreferences _preferences;
    private readonly string _initialTemplate;
    private readonly ToolTip _tooltips = new();
    private readonly CheckBox _ctrl = new() { Name = "CtrlModifier", Text = "Ctrl", AutoSize = true, Checked = true };
    private readonly CheckBox _shift = new() { Name = "ShiftModifier", Text = "Shift", AutoSize = true };
    private readonly CheckBox _alt = new() { Name = "AltModifier", Text = "Alt", AutoSize = true, Checked = true };
    private readonly CheckBox _win = new() { Name = "WinModifier", Text = "Win", AutoSize = true };
    private readonly ComboBox _key = new() { Name = "Key", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly ComboBox _mouse = new() { Name = "MouseButton", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly TextBox _path = new() { Name = "WatchPath", Dock = DockStyle.Fill };
    private readonly ComboBox _action = new() { Name = "Action", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly TextBox _name = new() { Name = "NewActionName", Dock = DockStyle.Fill };
    private readonly ComboBox _template = new() { Name = "TemplatePath", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly GroupBox _newAction = new() { Text = "New Action", Dock = DockStyle.Fill, AutoSize = true };
    private readonly Label _preview = new() { AutoSize = true, MaximumSize = new Size(590, 0), Padding = new Padding(0, 6, 0, 6) };
    public string? CreatedActionPath { get; private set; }
    private readonly Label _availability = new() { Name = "KeyAvailability", AccessibleName = "Key availability", AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(10, 6, 10, 6), Margin = new Padding(0, 6, 0, 6), BorderStyle = BorderStyle.FixedSingle };
    private readonly Button _create = new() { Text = "Create", Name = "CreateTrigger", AutoSize = true };
    private bool IsWatch => _kind is TriggerKind.WatchFolder or TriggerKind.WatchFile;
    private readonly NumericUpDown _hours = new() { Name = "IntervalHours", Maximum = 999, Width = 85 };
    private readonly NumericUpDown _minutes = new() { Name = "IntervalMinutes", Maximum = 59, Width = 75 };
    private readonly NumericUpDown _seconds = new() { Name = "IntervalSeconds", Maximum = 59, Width = 75 };
    private readonly Label _templateStatus = new() { Name = "TemplateStatus", AutoSize = true, MaximumSize = new Size(1050, 0) };
    private readonly System.Windows.Forms.Timer _templateDelay = new() { Interval = 350 };
    private bool _templateValid = true;
    private bool _watchPathEdited;
    private bool _settingTemplateDefaults;

    public NewTriggerDialog(string directory, TriggerKind kind, Action<IReadOnlyList<Binding>> validate, Action<Exception>? reportError = null, Func<Binding, KeyAvailability>? checkAvailability = null)
    {
        _directory = directory; _kind = kind; _validate = validate; _reportError = reportError;
        _checkAvailability = checkAvailability ?? (binding => KeyAvailability.Check(directory, binding));
        _preferences = new DialogPreferences(directory, reportError);
        var preferredDirectory = _preferences.CurrentDirectory();
        Text = "New " + DisplayName(kind) + " — WinOps";
        Name = "NewTriggerDialog";
        Icon = AppIcons.Enabled;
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
        table.Controls.Add(new Label { Text = IsWatch ? "Choose the watched path, enter an action name, and select a C# watch template." : "Choose a trigger and an existing action, or create an action from a C# template.", AutoSize = true, MaximumSize = new Size(1000, 0) });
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
            var keyRow = Row("Key", _key);
            keyRow.Controls.OfType<Label>().Single().Name = "KeyLabel";
            table.Controls.Add(keyRow);
            if (kind == TriggerKind.HotkeyMouse) _tooltips.SetToolTip(_key, "Optional: hold this key along with the modifiers while clicking, or choose (No held key).");
            if (kind == TriggerKind.HotkeyMouse)
            {
                _mouse.Items.AddRange(MouseGesture.Buttons); _mouse.SelectedIndex = 0;
                table.Controls.Add(Row("Mouse button", _mouse));
            }
        }
        else
        {
            _path.Text = kind == TriggerKind.WatchFolder ? @"%USERPROFILE%\Documents" : @"%USERPROFILE%\Path\Filename.xyz";
            var browse = new Button { Text = "Browse…", AutoSize = true };
            browse.Click += (_, _) => BrowseWatch();
            table.Controls.Add(Row(kind == TriggerKind.WatchFolder ? "Folder path" : "Full file path", _path, browse));
            table.Controls.Add(new Label { AutoSize = true, Text = kind == TriggerKind.WatchFolder ? "Watches immediate children; subfolders are not recursive." : "Watches changes, replacement, deletion, and recreation of this file." });
        }
        table.Controls.Add(_preview);
        if (kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse) table.Controls.Add(_availability);
        if (kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse)
            table.Controls.Add(new Label
            {
                Name = "AvailabilityScope", AutoSize = true, MaximumSize = new Size(ClientSize.Width - 64, 0),
                Text = kind == TriggerKind.Hotkey
                    ? "Checks WinOps, Windows, live menus, UI Automation and common shortcuts. Undetectable application usage remains unverified."
                    : "Checks WinOps, Windows, live menus, UI Automation and common shortcuts for the held key. External mouse usage remains unverified."
            });
        if (!IsWatch) _action.Items.AddRange(Directory.GetFiles(Path.Combine(directory, "Actions"), "*.cs").Select(Path.GetFileNameWithoutExtension).Order().Cast<object>().ToArray());
        _action.Items.Add("New Action…");
        _action.SelectedIndex = 0;
        var actionRow = Row("Action", _action); actionRow.Visible = !IsWatch; table.Controls.Add(actionRow);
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
        _initialTemplate = Path.Combine(directory, "Templates", kind switch { TriggerKind.HotkeyMouse => "Mouse.cs", TriggerKind.Hotkey => "Keyboard.cs", TriggerKind.WatchFolder => "WatchFolder.cs", _ => "WatchFile.cs" });
        _template.Text = _initialTemplate;
        newFields.Controls.Add(Row("Template .cs path", _template, browseTemplate));
        if (IsWatch)
        {
            var interval = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, WrapContents = false, Margin = Padding.Empty };
            interval.Controls.AddRange([_hours, new Label { Text = "hours", AutoSize = true, Padding = new Padding(0, 5, 8, 0) }, _minutes,
                new Label { Text = "minutes", AutoSize = true, Padding = new Padding(0, 5, 8, 0) }, _seconds,
                new Label { Text = "seconds", AutoSize = true, Padding = new Padding(0, 5, 0, 0) }]);
            newFields.Controls.Add(Row("Check interval", interval));
            newFields.Controls.Add(_templateStatus);
            newFields.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(980, 0), Text = "Defaults come from the template. Zero uses immediate change events; positive intervals check for changes periodically." });
        }
        newFields.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(600, 0), Text = "Type a full template path or browse. WinOps copies it into Actions, renames the class, and compiles it before saving." });
        _newAction.Controls.Add(newFields); table.Controls.Add(_newAction);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        _create.Click += (_, _) => Save(); buttons.Controls.AddRange([cancel, _create]); outer.Controls.Add(buttons, 0, 1);
        AcceptButton = _create; CancelButton = cancel;
        _action.SelectedIndexChanged += (_, _) => UpdateNewAction();
        foreach (var box in new[] { _ctrl, _shift, _alt, _win }) box.CheckedChanged += (_, _) => UpdatePreview();
        _key.SelectedIndexChanged += (_, _) => UpdatePreview();
        _mouse.SelectedIndexChanged += (_, _) => UpdatePreview();
        _path.TextChanged += (_, _) => { if (!_settingTemplateDefaults) _watchPathEdited = true; UpdatePreview(); };
        _template.TextChanged += (_, _) =>
        {
            _tooltips.SetToolTip(_template, _template.Text);
            if (IsWatch) { _templateValid = false; _create.Enabled = false; _templateDelay.Stop(); _templateDelay.Start(); }
        };
        _templateDelay.Tick += (_, _) => { _templateDelay.Stop(); LoadWatchDefaults(); };
        SizeChanged += (_, _) => _preview.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 64), 0);
        _preview.MaximumSize = new Size(ClientSize.Width - 64, 0);
        _tooltips.SetToolTip(_template, _template.Text);
        UpdateNewAction(); UpdatePreview();
        if (IsWatch) LoadWatchDefaults();
        Activated += (_, _) => { _ = UpdateAvailability(); };
    }

    public static string DisplayName(TriggerKind kind) => kind switch
    {
        TriggerKind.HotkeyMouse => "Hotkey+Mouse", TriggerKind.WatchFolder => "Watch Folder", TriggerKind.WatchFile => "Watch File", _ => "Hotkey"
    };

    private static TableLayoutPanel Row(string label, Control field, Control? button = null)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = button == null ? 2 : 3, Margin = new Padding(0, 8, 0, 8) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (button != null) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        row.Controls.Add(field, 1, 0);
        if (button != null) row.Controls.Add(button, 2, 0);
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
        _ = UpdateAvailability();
    }
    private async Task<bool> UpdateAvailability()
    {
        if (IsWatch) { _create.Enabled = _templateValid; return _templateValid; }
        var version = ++_availabilityVersion;
        KeyAvailability result;
        try
        {
            var prefix = _kind == TriggerKind.HotkeyMouse ? "HotkeyMouse:" : "";
            var candidate = Configuration.Parse(prefix + GestureText() + "=AvailabilityCheck").Single();
            result = _checkAvailability(candidate);
            if (result.Available || result.IsLikely)
            {
                ShowAvailability(result.IsLikely ? result : new(true, "Checking application shortcuts…", "UI Automation is checking exposed shortcuts. Unexposed shortcuts remain unverified."), checking: true);
                result = await KeyAvailability.WithAutomationAsync(candidate, result);
                if (IsDisposed || version != _availabilityVersion) return false;
            }
        }
        catch (Exception ex) { result = new(false, "Choose a valid key combination", ex.Message); }
        if (IsDisposed || version != _availabilityVersion) return false;
        ShowAvailability(result);
        return result.Available;
    }
    private void ShowAvailability(KeyAvailability result, bool checking = false)
    {
        _availability.Text = result.Message;
        _availability.ForeColor = result.Available ? Color.Yellow : Color.White;
        _availability.BackColor = result.Available ? Color.Blue : Color.Pink;
        _tooltips.SetToolTip(_availability, result.Details);
        _create.Enabled = result.Available && !checking;
    }
    private void LoadWatchDefaults()
    {
        try
        {
            var defaults = WatchTemplates.ReadDefaults(Environment.ExpandEnvironmentVariables(_template.Text.Trim().Trim('"')));
            _settingTemplateDefaults = true;
            try { if (!_watchPathEdited) _path.Text = defaults.Path; }
            finally { _settingTemplateDefaults = false; }
            _hours.Value = (decimal)Math.Floor(defaults.Interval.TotalHours); _minutes.Value = defaults.Interval.Minutes; _seconds.Value = defaults.Interval.Seconds;
            _templateValid = true; _templateStatus.ForeColor = SystemColors.ControlText;
            _templateStatus.Text = "Template defaults loaded. The chosen path and interval will be written into the copied .cs file.";
        }
        catch (Exception ex) { _templateValid = false; _templateStatus.ForeColor = Color.Maroon; _templateStatus.Text = ex.Message; }
        _create.Enabled = _templateValid;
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
    private async void Save()
    {
        try
        {
            if (!await UpdateAvailability()) return;
            var newAction = _newAction.Enabled;
            var name = newAction ? _name.Text.Trim() : (string)_action.SelectedItem!;
            var prefix = _kind switch { TriggerKind.HotkeyMouse => "HotkeyMouse:", TriggerKind.WatchFolder => "WatchFolder:", TriggerKind.WatchFile => "WatchFile:", _ => "" };
            var trigger = _kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse ? GestureText() : _path.Text.Trim().Trim('"');
            var binding = Configuration.Parse(prefix + trigger + "=" + name).Single();
            CreatedActionPath = NewTriggerService.Add(_directory, binding, newAction ? name : null,
                newAction ? Environment.ExpandEnvironmentVariables(_template.Text.Trim().Trim('"')) : null, _validate,
                IsWatch ? new WatchCreationSettings(trigger, (int)_hours.Value, (int)_minutes.Value, (int)_seconds.Value) : null);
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
        if (disposing) { _tooltips.Dispose(); _templateDelay.Stop(); _templateDelay.Dispose(); }
        base.Dispose(disposing);
    }
}
