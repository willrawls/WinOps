// Builds keyboard, mouse and watch bindings without changing disk until Create succeeds.
// Availability reads the one-shot startup scan; dialog opening and key edits never initiate UI Automation.
namespace WinOps;

public sealed class NewTriggerDialog : Form
{
    private readonly string _directory;
    private readonly TriggerKind _kind;
    private readonly Action<IReadOnlyList<Binding>> _validate;
    private readonly Action<Exception>? _reportError;
    private readonly Func<Binding, KeyAvailability> _checkAvailability;
    private Binding? _availabilityCandidate;
    private KeyAvailability? _baseAvailability;
    private readonly System.Windows.Forms.Timer _scanProgress = new() { Interval = 1000 };
    private readonly Label _scanStatus = new() { Name = "StartupScanStatus", AutoSize = true, MaximumSize = new Size(1100, 0) };
    private readonly DialogPreferences _preferences;
    private readonly string _initialTemplate;
    private readonly ToolTip _tooltips = new();
    private readonly ShortcutKeyboard _keyboard = new();
    private readonly TextBox _nextKeys = new() { Name = "SequenceNextKeys", Dock = DockStyle.Fill, PlaceholderText = "Optional: R or R+N (same modifiers on every press)" };
    private readonly ComboBox _mouse = new() { Name = "MouseButton", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly PathHistoryComboBox _path;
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
    private bool _triggerAvailable;

    public NewTriggerDialog(string directory, TriggerKind kind, Action<IReadOnlyList<Binding>> validate, Action<Exception>? reportError = null, Func<Binding, KeyAvailability>? checkAvailability = null)
    {
        _directory = directory; _kind = kind; _validate = validate; _reportError = reportError;
        _checkAvailability = checkAvailability ?? (binding => KeyAvailability.Check(directory, binding));
        _preferences = new DialogPreferences(directory, reportError);
        _path = new PathHistoryComboBox(_preferences, () => _kind == TriggerKind.WatchFolder, reportError) { Name = "WatchPath", Dock = DockStyle.Fill };
        _path.ReloadHistory();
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
        // Keep path rows and the virtual keyboard inside the viewport; allow vertical scrolling for smaller monitors.
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        outer.Controls.Add(table, 0, 0);
        table.Controls.Add(new Label { Text = IsWatch ? "Choose the watched path, enter an action name, and select a C# watch template." : "Choose a trigger and an existing action, or create an action from a C# template.", AutoSize = true, MaximumSize = new Size(1000, 0) });
        if (kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse)
        {
            table.Controls.Add(_keyboard);
            if (kind == TriggerKind.Hotkey)
            {
                table.Controls.Add(Row("Next keys (0–2)", _nextKeys));
                table.Controls.Add(new Label { AutoSize = true, Text = "For 1 → R, choose 1 above and enter R here. For 1 → 1 enter 1. Release each regular key before pressing the next. Timeout: 1.5 seconds between presses.", MaximumSize = new Size(1000, 0) });
            }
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
                    ? "Checks WinOps, Windows, native menus, common shortcuts and the startup scan snapshot. Undetected application usage remains unverified."
                    : "Checks WinOps, Windows, native menus, common shortcuts and the startup snapshot. External mouse usage remains unverified."
            });
        if (!IsWatch) table.Controls.Add(_scanStatus);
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
        _name.TextChanged += (_, _) => UpdateCreateEnabled();
        _keyboard.SelectionChanged += UpdatePreview;
        _nextKeys.TextChanged += (_, _) => UpdatePreview();
        _mouse.SelectedIndexChanged += (_, _) => UpdatePreview();
        _path.TextChanged += (_, _) => { if (!_settingTemplateDefaults) _watchPathEdited = true; UpdatePreview(); };
        _template.TextChanged += (_, _) =>
        {
            _tooltips.SetToolTip(_template, _template.Text);
            if (IsWatch) { _templateValid = false; _create.Enabled = false; _templateDelay.Stop(); _templateDelay.Start(); }
            else UpdateCreateEnabled();
        };
        _templateDelay.Tick += (_, _) => { _templateDelay.Stop(); LoadWatchDefaults(); };
        SizeChanged += (_, _) => _preview.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 64), 0);
        _preview.MaximumSize = new Size(ClientSize.Width - 64, 0);
        _tooltips.SetToolTip(_template, _template.Text);
        UpdateNewAction(); UpdatePreview();
        if (IsWatch) LoadWatchDefaults();
        Activated += (_, _) => { _ = UpdateAvailability(); };
        // Refresh only in-memory progress/results. A timer tick must never launch or repeat UI Automation calls.
        _scanProgress.Tick += (_, _) => RefreshAvailabilityFromSnapshot();
        Shown += (_, _) => { if (!IsWatch) _scanProgress.Start(); };
        DarkOwlTheme.Apply(this); RefreshAvailabilityFromSnapshot();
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

    private void UpdateNewAction() { _newAction.Enabled = _action.SelectedIndex == _action.Items.Count - 1; UpdateCreateEnabled(); }
    private void UpdateCreateEnabled()
    {
        var validName = !_newAction.Enabled || System.Text.RegularExpressions.Regex.IsMatch(_name.Text.Trim(), @"^[A-Za-z_][A-Za-z0-9_]*$");
        _create.Enabled = (IsWatch ? _templateValid : _triggerAvailable) && validName;
    }
    // Read canonical names from the virtual keyboard; punctuation glyphs remain display-only.
    private string GestureText()
    {
        return _keyboard.GestureText + (_kind == TriggerKind.HotkeyMouse ? "+" + (string)_mouse.SelectedItem! :
            _nextKeys.Text.Trim().Length > 0 ? "+" + _nextKeys.Text.Trim() : "");
    }
    private void UpdatePreview()
    {
        _preview.Text = _kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse ? "Trigger: " + GestureText() : "Trigger: " + _path.Text;
        _tooltips.SetToolTip(_path, _path.Text);
        _ = UpdateAvailability();
    }
    // Recheck immediate mappings/registration on edit or save, then merge the in-memory startup snapshot.
    private bool UpdateAvailability()
    {
        if (IsWatch) { UpdateCreateEnabled(); return _create.Enabled; }
        _availabilityCandidate = null;
        try
        {
            var prefix = _kind == TriggerKind.HotkeyMouse ? "HotkeyMouse:" : "";
            var candidate = Configuration.Parse(prefix + GestureText() + "=AvailabilityCheck").Single();
            _baseAvailability = _checkAvailability(candidate);
            _availabilityCandidate = candidate;
        }
        catch (Exception ex) { _baseAvailability = new(false, "Choose a valid key combination", ex.Message); }
        RefreshAvailabilityFromSnapshot();
        return _create.Enabled;
    }
    // Update late scan discoveries without contacting external applications from the UI timer.
    private void RefreshAvailabilityFromSnapshot()
    {
        if (IsDisposed || IsWatch || _baseAvailability == null) return;
        var result = _baseAvailability;
        if ((result.Available || result.IsLikely) && _availabilityCandidate is { } candidate)
        {
            var snapshot = AutomationShortcuts.Snapshot(candidate);
            result = snapshot.Usage == null ? result with { Details = result.Details + " " + snapshot.Details }
                : new(false, "Shortcut exposed by a running application (UI Automation)", snapshot.Usage + ". " + snapshot.Details);
        }
        _scanStatus.Text = AutomationShortcuts.Status;
        ShowAvailability(result);
    }
    private void ShowAvailability(KeyAvailability result, bool checking = false)
    {
        _availability.Text = result.Message;
        _availability.ForeColor = result.Available ? Color.Yellow : Color.White;
        _availability.BackColor = result.Available ? Color.Blue : Color.Pink;
        _tooltips.SetToolTip(_availability, result.Details);
        _triggerAvailable = result.Available && !checking; UpdateCreateEnabled();
    }
    // Compile template metadata and load interval/path defaults without overwriting a path the user already edited.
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
        UpdateCreateEnabled();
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
    // Revalidate immediately before the service commits, then let the source watcher activate the new binding.
    private void Save()
    {
        try
        {
            if (!UpdateAvailability()) return;
            var newAction = _newAction.Enabled;
            var name = newAction ? _name.Text.Trim() : (string)_action.SelectedItem!;
            var prefix = _kind switch { TriggerKind.HotkeyMouse => "HotkeyMouse:", TriggerKind.WatchFolder => "WatchFolder:", TriggerKind.WatchFile => "WatchFile:", _ => "" };
            var trigger = _kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse ? GestureText() : _path.Text.Trim().Trim('"');
            var binding = Configuration.Parse(prefix + trigger + "=" + name).Single();
            CreatedActionPath = NewTriggerService.Add(_directory, binding, newAction ? name : null,
                newAction ? Environment.ExpandEnvironmentVariables(_template.Text.Trim().Trim('"')) : null, _validate,
                IsWatch ? new WatchCreationSettings(trigger, (int)_hours.Value, (int)_minutes.Value, (int)_seconds.Value) : null);
            if (_kind is TriggerKind.WatchFolder or TriggerKind.WatchFile)
            {
                RememberDirectory(_kind == TriggerKind.WatchFolder ? binding.Path! : Path.GetDirectoryName(binding.Path!)!);
                try { _preferences.RememberPath(binding.Path!, _kind == TriggerKind.WatchFolder); }
                catch (Exception ex) { _reportError?.Invoke(ex); }
            }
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
        if (disposing) { _tooltips.Dispose(); _templateDelay.Stop(); _templateDelay.Dispose(); _scanProgress.Stop(); _scanProgress.Dispose(); }
        base.Dispose(disposing);
    }
}
