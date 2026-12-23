namespace WinOps;

/// <summary>Edits a single config row. Nothing is written until the host validates and saves it.</summary>
public sealed class BindingEditorDialog : Form
{
    private sealed record KindChoice(string Label, TriggerKind Kind);
    private readonly ComboBox _kind = new() { Name = "TriggerKind", DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, DisplayMember = "Label" };
    private readonly ComboBox _action = new() { Name = "ActionChoice", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, DisplayMember = "Name", DropDownWidth = 700 };
    private readonly CheckBox _ctrl = new() { Text = "Ctrl", AutoSize = true }, _shift = new() { Text = "Shift", AutoSize = true },
        _alt = new() { Text = "Alt", AutoSize = true }, _win = new() { Text = "Win", AutoSize = true };
    private readonly NumericUpDown _count = new() { Name = "KeyCount", Minimum = 1, Maximum = 3, Width = 65 };
    private readonly ComboBox[] _keys = Enumerable.Range(1, 3).Select(i => new ComboBox { Name = "Key" + i, DropDownStyle = ComboBoxStyle.DropDownList, Width = 115, DisplayMember = "Label" }).ToArray();
    private readonly Label[] _keySeparators = Enumerable.Range(1, 3).Select(i => new Label { Name = "KeySeparator" + i, Text = "→", AutoSize = true, Padding = new Padding(4, 4, 4, 0) }).ToArray();
    private readonly ComboBox _mouse = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly FlowLayoutPanel _keyboard = new() { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
    private readonly TableLayoutPanel _parameters = new() { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1 };
    private readonly TextBox _rawArguments = new() { Name = "AdditionalArguments", Dock = DockStyle.Fill, PlaceholderText = "Optional comma-separated arguments; quote values containing commas" };
    private readonly Label _status = new() { Name = "EditorStatus", AutoSize = true, MaximumSize = new Size(1020, 0), Padding = new Padding(0, 8, 0, 8) };
    private readonly Button _saveButton = new() { Name = "SaveBinding", Text = "Save", AutoSize = true };
    private readonly DialogPreferences _preferences;
    private readonly PathHistoryComboBox _watchPath;
    private readonly List<(ActionParameter Parameter, Control Field)> _fields = [];
    private readonly Dictionary<string, string[]> _argumentDrafts = new(StringComparer.Ordinal);
    private readonly Action<Binding> _save;
    private string? _argumentAction;
    private bool _extraArguments;
    private bool _updating = true;
    private readonly Dictionary<string, string> _newTemplates = new(StringComparer.Ordinal);
    private readonly bool _creating;
    private readonly Func<Binding, KeyAvailability>? _availability;
    private readonly System.Windows.Forms.Timer _availabilityDelay = new() { Interval = 350 };
    private readonly System.Windows.Forms.Timer _snapshotPoll = new() { Interval = 1000 };
    private Binding? _availabilityCandidate;
    private KeyAvailability? _availabilityResult;
    public string? NewActionName => _action.SelectedItem is ActionMetadata action && _newTemplates.ContainsKey(action.Name) ? action.Name : null;
    public string? NewActionTemplate => NewActionName is { } name ? _newTemplates[name] : null;
    public Binding? Result { get; private set; }

    public BindingEditorDialog(string directory, ConfigurationRow row, IEnumerable<ActionMetadata> actions, Action<Binding> save, bool creating = false, TriggerKind initialKind = TriggerKind.Hotkey, Func<Binding, KeyAvailability>? availability = null)
    {
        _save = save; _creating = creating; _availability = availability; _preferences = new DialogPreferences(directory);
        _availabilityDelay.Tick += (_, _) => CheckAvailability();
        _snapshotPoll.Tick += (_, _) => RefreshAvailabilitySnapshot();
        Shown += (_, _) => { if (_availability != null) _snapshotPoll.Start(); };
        _parameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _watchPath = new PathHistoryComboBox(_preferences, () => SelectedKind == TriggerKind.WatchFolder) { Name = "WatchPath", Dock = DockStyle.Fill };
        Text = creating ? "New " + NewTriggerDialog.DisplayName(initialKind) + " — WinOps" : "Edit configuration — WinOps"; Icon = AppIcons.Enabled; Font = new Font("Segoe UI", 10);
        if (creating) _saveButton.Text = "Create";
        AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterParent;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(1180, area.Width - 60), Math.Min(700, area.Height - 80));
        MinimumSize = new Size(Math.Min(900, area.Width - 40), Math.Min(550, area.Height - 40));
        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(20) };
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 1 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); outer.Controls.Add(body);
        body.Controls.Add(new Label { Text = "Trigger and action", AutoSize = true, Font = new Font(Font.FontFamily, 18, FontStyle.Bold), Margin = new Padding(0, 0, 0, 14) });
        _kind.Items.AddRange(new object[] { new KindChoice("Shortcut", TriggerKind.Hotkey), new KindChoice("Shortcut + mouse", TriggerKind.HotkeyMouse), new KindChoice("Watch folder", TriggerKind.WatchFolder), new KindChoice("Watch file", TriggerKind.WatchFile), new KindChoice("Manual only", TriggerKind.Unbound) });
        body.Controls.Add(Row("Trigger type", _kind));
        _keyboard.Controls.AddRange([_ctrl, _shift, _alt, _win, new Label { Text = "Keys", AutoSize = true, Padding = new Padding(16, 4, 4, 0) }, _count]);
        for (var i = 0; i < 3; i++)
        {
            _keys[i].Items.AddRange(EditorShortcut.Choices.Cast<object>().ToArray());
            _keyboard.Controls.Add(_keySeparators[i]);
            _keyboard.Controls.Add(_keys[i]); _keys[i].SelectedIndex = 0;
            _keys[i].SelectedIndexChanged += (_, _) => UpdatePreview();
        }
        body.Controls.Add(_keyboard);
        body.Controls.Add(new Label { Text = "Letters, digits and punctuation only. Symbols such as {, :, and ? require Shift. Release repeated keys; each next press has a 1.5-second timeout.", AutoSize = true, MaximumSize = new Size(1000, 0), Margin = new Padding(0, 8, 0, 12) });
        _mouse.Items.AddRange(MouseGesture.Buttons); _mouse.SelectedIndex = 0; body.Controls.Add(Row("Mouse button", _mouse));
        body.Controls.Add(Row("Watch path", _watchPath, () => Browse(_watchPath, SelectedKind == TriggerKind.WatchFolder)));
        foreach (var action in actions.OrderBy(a => a.Name)) _action.Items.Add(action);
        body.Controls.Add(Row("Action", _action)); body.Controls.Add(_parameters); body.Controls.Add(_status);
        if (creating)
        {
            var newAction = new Button { Name = "CreateActionSource", Text = "New action from template…", AutoSize = true };
            newAction.Click += (_, _) => PrepareNewAction(directory, initialKind); body.Controls.Add(newAction);
        }
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([cancel, _saveButton]); outer.Controls.Add(buttons, 0, 1); Controls.Add(outer); AcceptButton = _saveButton; CancelButton = cancel;
        var binding = row.Binding;
        _kind.SelectedIndex = _kind.Items.Cast<KindChoice>().ToList().FindIndex(item => item.Kind == (creating ? initialKind : binding?.Kind ?? TriggerKind.Hotkey));
        _kind.Enabled = !creating;
        if (binding is { Kind: TriggerKind.Hotkey or TriggerKind.HotkeyMouse })
        {
            var mask = binding.Kind == TriggerKind.Hotkey ? binding.Hotkey.Modifiers : binding.Mouse!.Modifiers;
            _ctrl.Checked = (mask & 2) != 0; _shift.Checked = (mask & 4) != 0; _alt.Checked = (mask & 1) != 0; _win.Checked = (mask & 8) != 0;
            var keys = binding.Kind == TriggerKind.Hotkey ? binding.Keys : binding.Mouse!.VirtualKey == 0 ? Array.Empty<Hotkey>() : new[] { new Hotkey(mask, binding.Mouse.VirtualKey) };
            if (binding.Kind == TriggerKind.HotkeyMouse) { _count.Minimum = 0; _count.Maximum = 1; }
            _count.Value = keys.Count;
            for (var i = 0; i < keys.Count; i++) _keys[i].SelectedItem = EditorShortcut.ForKey(keys[i]);
            if (binding.Mouse != null) _mouse.SelectedItem = binding.Mouse.Button;
        }
        else { _ctrl.Checked = true; _alt.Checked = true; }
        _watchPath.ReloadHistory(); _watchPath.Text = binding?.Text ?? "";
        var actionName = binding?.ActionName;
        if (actionName == null) { try { actionName = ActionCall.Parse(row.Action).Name; } catch (FormatException) { } }
        _action.SelectedIndex = _action.Items.Cast<ActionMetadata>().ToList().FindIndex(item => item.Name == actionName);
        if (creating && _action.Items.Count > 0) _action.SelectedIndex = 0;
        if (binding != null) _argumentDrafts[binding.ActionName] = binding.Arguments.ToArray();
        _action.SelectedIndexChanged += (_, _) => { RememberArgumentDraft(); BuildParameters(); UpdatePreview(); };
        _kind.SelectedIndexChanged += (_, _) => UpdatePreview(); _count.ValueChanged += (_, _) => UpdatePreview(); _mouse.SelectedIndexChanged += (_, _) => UpdatePreview();
        foreach (var check in new[] { _ctrl, _shift, _alt, _win }) check.CheckedChanged += (_, _) => UpdatePreview();
        _watchPath.TextChanged += (_, _) => UpdatePreview(); _rawArguments.TextChanged += (_, _) => UpdatePreview();
        _saveButton.Click += (_, _) => Save();
        BuildParameters(); DarkOwlTheme.Apply(this); _updating = false; UpdatePreview();
        SizeChanged += (_, _) => _status.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 65), 0);
    }

    private TriggerKind SelectedKind => (_kind.SelectedItem as KindChoice)?.Kind ?? TriggerKind.Hotkey;
    private static TableLayoutPanel Row(string label, Control field, Action? browse = null)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = browse == null ? 2 : 3, Margin = new Padding(0, 7, 0, 7) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (browse != null) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(new Label { Text = label, AutoSize = true, MaximumSize = new Size(145, 0), Anchor = AnchorStyles.Left }); row.Controls.Add(field);
        if (browse != null) { var button = new Button { Text = "Browse…", AutoSize = true }; button.Click += (_, _) => browse(); row.Controls.Add(button); }
        return row;
    }
    private void RememberArgumentDraft()
    {
        if (_argumentAction == null) return;
        try { _argumentDrafts[_argumentAction] = Arguments(); } catch (FormatException) { }
    }
    private string[] Arguments()
    {
        if (_fields.Count > 0) return _fields.Select(item => item.Field.Text.Trim())
            .Concat(_extraArguments ? ActionCall.Parse("Action(" + _rawArguments.Text + ")").Arguments : []).ToArray();
        return ActionCall.Parse("Action(" + _rawArguments.Text + ")").Arguments.ToArray();
    }
    private void BuildParameters()
    {
        _parameters.SuspendLayout();
        // The shared raw argument box is reused; detach it before disposing its old layout row.
        _rawArguments.Parent?.Controls.Remove(_rawArguments);
        while (_parameters.Controls.Count > 0) { var old = _parameters.Controls[0]; _parameters.Controls.Remove(old); old.Dispose(); }
        _fields.Clear(); _extraArguments = false; _argumentAction = (_action.SelectedItem as ActionMetadata)?.Name;
        if (_action.SelectedItem is ActionMetadata action)
        {
            var values = _argumentDrafts.GetValueOrDefault(action.Name) ?? [];
            if (action.Parameters.Count == 0)
            {
                var call = new ActionCall(action.Name, values).Text; _rawArguments.Text = values.Length == 0 ? "" : call[(call.IndexOf('(') + 1)..^1];
                _parameters.Controls.Add(Row("Arguments", _rawArguments));
            }
            else for (var i = 0; i < action.Parameters.Count; i++)
            {
                var parameter = action.Parameters[i]; Control field;
                if (parameter.Input is ActionInputKind.File or ActionInputKind.Folder)
                {
                    var history = new PathHistoryComboBox(_preferences, () => parameter.Input == ActionInputKind.Folder) { Dock = DockStyle.Fill };
                    history.ReloadHistory(); field = history;
                }
                else field = new TextBox { Dock = DockStyle.Fill };
                field.Name = "Parameter" + i; field.Text = i < values.Length ? values[i] : parameter.DefaultValue ?? "";
                field.TextChanged += (_, _) => UpdatePreview(); _fields.Add((parameter, field));
                _parameters.Controls.Add(Row(parameter.Name, field, parameter.Input == ActionInputKind.None ? null : () => Browse(field, parameter.Input == ActionInputKind.Folder)));
            }
            if (action.Parameters.Count > 0 && values.Length > action.Parameters.Count)
            {
                // Never silently truncate a legacy call when a schema is added later.
                _extraArguments = true;
                var call = new ActionCall(action.Name, values.Skip(action.Parameters.Count).ToArray()).Text;
                _rawArguments.Text = call[(call.IndexOf('(') + 1)..^1];
                _parameters.Controls.Add(Row("Extra arguments", _rawArguments));
            }
        }
        DarkOwlTheme.Apply(_parameters); _parameters.ResumeLayout();
    }
    private Binding BuildBinding()
    {
        if (_action.SelectedItem is not ActionMetadata action) throw new FormatException("Choose an action.");
        var kind = SelectedKind; string trigger;
        if (kind == TriggerKind.Unbound) trigger = "";
        else if (kind is TriggerKind.WatchFolder or TriggerKind.WatchFile) trigger = (kind == TriggerKind.WatchFolder ? "WatchFolder:" : "WatchFile:") + _watchPath.Text.Trim();
        else
        {
            var mask = (_ctrl.Checked ? 2u : 0) | (_shift.Checked ? 4u : 0) | (_alt.Checked ? 1u : 0) | (_win.Checked ? 8u : 0);
            var labels = _keys.Take((int)_count.Value).Select(key => (key.SelectedItem as EditorKey)?.Label ?? "");
            trigger = EditorShortcut.Build(mask, _count.Value == 0 ? new[] { "A" } : labels);
            if (_count.Value == 0) trigger = trigger[..trigger.LastIndexOf('+')];
            if (kind == TriggerKind.HotkeyMouse) trigger = "HotkeyMouse:" + trigger + "+" + _mouse.SelectedItem;
        }
        var args = Arguments(); if (args.Any(string.IsNullOrWhiteSpace)) throw new FormatException("Complete every action parameter.");
        return Configuration.Parse(trigger + "=" + new ActionCall(action.Name, args).Text).Single();
    }
    private void UpdatePreview()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            var keyboard = SelectedKind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse; _keyboard.Enabled = keyboard; _keyboard.Visible = keyboard;
            _count.Minimum = SelectedKind == TriggerKind.HotkeyMouse ? 0 : 1;
            _count.Maximum = SelectedKind == TriggerKind.HotkeyMouse ? 1 : 3;
            _count.Enabled = keyboard;
            for (var i = 0; i < 3; i++)
            { _keys[i].Enabled = keyboard && i < _count.Value; _keys[i].Visible = keyboard && i < _count.Value; _keySeparators[i].Visible = keyboard && i < _count.Value; }
            if (keyboard && _keys.Take((int)_count.Value).Any(key => (key.SelectedItem as EditorKey)?.NeedsShift == true)) _shift.Checked = true;
            _mouse.Parent!.Visible = SelectedKind == TriggerKind.HotkeyMouse; _watchPath.Parent!.Visible = SelectedKind is TriggerKind.WatchFile or TriggerKind.WatchFolder;
            _availabilityDelay.Stop(); _availabilityCandidate = null; _availabilityResult = null;
            var candidate = BuildBinding(); _status.Text = candidate.ConfigLine; _status.ForeColor = DarkOwlTheme.Accent; _saveButton.Enabled = true;
            if (_availability != null && keyboard)
            { _availabilityCandidate = candidate; _saveButton.Enabled = false; _status.Text += "\r\nChecking shortcut availability…"; _availabilityDelay.Start(); }
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException) { _availabilityDelay.Stop(); _availabilityCandidate = null; _status.Text = ex.Message; _status.ForeColor = DarkOwlTheme.Error; _saveButton.Enabled = false; }
        finally { _updating = false; }
    }
    private void CheckAvailability()
    {
        _availabilityDelay.Stop();
        if (_availabilityCandidate is not { } candidate || _availability == null || IsDisposed) return;
        _availabilityResult = _availability(candidate);
        RefreshAvailabilitySnapshot();
    }
    private void RefreshAvailabilitySnapshot()
    {
        if (IsDisposed || _availabilityCandidate is not { } candidate || _availabilityResult is not { } result) return;
        if (result.Available || result.IsLikely)
        {
            var snapshot = AutomationShortcuts.Snapshot(candidate); // Cached startup data only; never starts another scan.
            if (snapshot.Usage != null) result = new(false, "Shortcut advertised by an application: " + snapshot.Usage);
        }
        _status.Text = candidate.ConfigLine + "\r\n" + result.Message;
        _status.ForeColor = result.Available ? DarkOwlTheme.Accent : DarkOwlTheme.Error;
        _saveButton.Enabled = result.Available;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _availabilityDelay.Dispose(); _snapshotPoll.Dispose(); }
        base.Dispose(disposing);
    }
    private void Save()
    {
        try
        {
            var binding = BuildBinding();
            if (_availability != null && binding.Kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse)
            { CheckAvailability(); if (!_saveButton.Enabled) return; }
            _save(binding);
            if (_creating && NewActionTemplate is { } template)
                try { _preferences.RememberDirectory(Path.GetDirectoryName(template)!); } catch (Exception) { }
            foreach (var item in _fields.Where(item => item.Parameter.Input != ActionInputKind.None))
                try
                {
                    var folder = item.Parameter.Input == ActionInputKind.Folder;
                    var path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(item.Field.Text));
                    _preferences.RememberPath(path, folder);
                    var directory = folder ? path : Path.GetDirectoryName(path)!;
                    while (!Directory.Exists(directory) && Path.GetDirectoryName(directory) is { } parent) directory = parent;
                    _preferences.RememberDirectory(directory);
                }
                catch (Exception ex) { _status.Text = "Saved; recent path could not be remembered: " + ex.Message; }
            Result = binding; DialogResult = DialogResult.OK; Close();
        }
        catch (Exception ex) { _status.Text = ex.Message; _status.ForeColor = DarkOwlTheme.Error; }
    }
    private void Browse(Control field, bool folder)
    {
        if (folder)
        {
            using var chooser = new FolderBrowserDialog { Description = "Choose folder", UseDescriptionForTitle = true, InitialDirectory = _preferences.CurrentDirectory() };
            if (chooser.ShowDialog(this) == DialogResult.OK) field.Text = chooser.SelectedPath;
        }
        else
        {
            using var chooser = new OpenFileDialog { Filter = "All files (*.*)|*.*", InitialDirectory = _preferences.CurrentDirectory() };
            if (chooser.ShowDialog(this) == DialogResult.OK) field.Text = chooser.FileName;
        }
    }

    private void PrepareNewAction(string directory, TriggerKind kind)
    {
        // Compile metadata in isolation to discover the same parameter fields used by existing
        // actions. Source/config files are only created by the final Create callback.
        using var dialog = new Form { Text = "New action source — WinOps", Font = Font, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(Math.Min(1100, Screen.FromControl(this).WorkingArea.Width - 60), 280), MinimumSize = new Size(700, 280) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(20) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var name = new TextBox { Name = "NewActionName", Dock = DockStyle.Fill };
        var template = new ComboBox { Name = "TemplatePath", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
        var folder = Path.Combine(directory, "Templates");
        if (Directory.Exists(folder)) template.Items.AddRange(Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Order().Cast<object>().ToArray());
        template.Text = Path.Combine(folder, kind == TriggerKind.HotkeyMouse ? "Mouse.cs" : "Keyboard.cs");
        layout.Controls.Add(Row("Action name", name));
        layout.Controls.Add(Row("Template .cs path", template, () =>
        {
            using var chooser = new OpenFileDialog { Filter = "C# template (*.cs)|*.cs", InitialDirectory = _preferences.CurrentDirectory() };
            if (chooser.ShowDialog(dialog) == DialogResult.OK) template.Text = chooser.FileName;
        }));
        var error = new Label { Name = "TemplateError", AutoSize = true, MaximumSize = new Size(1000, 0) }; layout.Controls.Add(error);
        var prepare = new Button { Text = "Use this action", Name = "PrepareAction", AutoSize = true }; layout.Controls.Add(prepare); dialog.Controls.Add(layout); dialog.AcceptButton = prepare;
        prepare.Click += (_, _) =>
        {
            try
            {
                var actionName = name.Text.Trim();
                if (!System.Text.RegularExpressions.Regex.IsMatch(actionName, @"^[A-Za-z_][A-Za-z0-9_]*$")) throw new FormatException("Enter a C# class/file name without .cs.");
                if (_action.Items.Cast<ActionMetadata>().Any(action => action.Name == actionName) || File.Exists(Path.Combine(directory, "Actions", actionName + ".cs"))) throw new IOException("That action name already exists.");
                var path = Environment.ExpandEnvironmentVariables(template.Text.Trim().Trim('"'));
                if (!Path.IsPathFullyQualified(path)) throw new FormatException("Enter the full template path or browse.");
                var source = NewTriggerService.RenameTemplate(File.ReadAllText(path), actionName);
                using var compiled = new ActionCompiler().Compile(Path.Combine(directory, "Actions", actionName + ".cs"), source);
                _newTemplates.Add(actionName, path); _action.Items.Add(compiled.Metadata); _action.SelectedItem = compiled.Metadata;
                dialog.DialogResult = DialogResult.OK; dialog.Close();
            }
            catch (Exception ex) { error.Text = ex.Message; error.ForeColor = DarkOwlTheme.Error; }
        };
        DarkOwlTheme.Apply(dialog); dialog.ShowDialog(this);
    }
}
