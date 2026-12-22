// Maps declared action inputs to a wide file/folder prompt.
// Paths are validated before dispatch; canceling produces no action execution.
namespace WinOps;

public sealed record ActionPathInput(string? FolderPath = null, string? FilePath = null);

public static class ActionInputs
{
    // Determine whether a trigger already supplied the input declared by action metadata.
    public static bool IsSatisfied(ActionInputKind input, ActionContext context) => input switch
    {
        ActionInputKind.None => true,
        ActionInputKind.Folder => !string.IsNullOrEmpty(context.FolderPath),
        ActionInputKind.File => !string.IsNullOrEmpty(context.FilePath),
        ActionInputKind.FolderOrFile => !string.IsNullOrEmpty(context.FolderPath) || !string.IsNullOrEmpty(context.FilePath),
        ActionInputKind.FolderPair => context.Arguments.Count == 2,
        _ => false
    };

    // Copy the selected absolute path into a new context, preserving the original trigger/window information.
    public static ActionContext Apply(ActionContext context, ActionPathInput input)
        => context with { FolderPath = input.FolderPath, FilePath = input.FilePath };
}

public sealed class ActionInputDialog : Form
{
    private readonly DialogPreferences _preferences;
    private readonly ComboBox _kind = new() { Name = "InputKind", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly PathHistoryComboBox _path;
    private readonly Label _fullPath = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 10, 0, 10) };
    private readonly ToolTip _tooltips = new();
    private readonly Action<Exception>? _reportError;
    private readonly bool _allowMissingFolder;
    public ActionPathInput? Result { get; private set; }

    public ActionInputDialog(string directory, ActionMetadata metadata, string? initialPath = null, Action<Exception>? reportError = null, bool allowMissingFolder = false)
    {
        _allowMissingFolder = allowMissingFolder;
        if (metadata.Input == ActionInputKind.None) throw new ArgumentException("This action does not require a path.");
        _preferences = new DialogPreferences(directory, reportError); _reportError = reportError;
        _path = new PathHistoryComboBox(_preferences, () => _kind.Text == "Folder", reportError) { Name = "InputPath", Dock = DockStyle.Fill };
        Text = "Run " + metadata.Name + " — WinOps"; Icon = AppIcons.Enabled;
        StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(1200, area.Width - 80), 340);
        MinimumSize = new Size(Math.Min(950, area.Width - 40), 300);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        var description = new Label { Text = metadata.Description, AutoSize = true, MaximumSize = new Size(ClientSize.Width - 40, 0) };
        layout.Controls.Add(description, 0, 0);
        if (metadata.Input is ActionInputKind.Folder or ActionInputKind.FolderOrFile) _kind.Items.Add("Folder");
        if (metadata.Input is ActionInputKind.File or ActionInputKind.FolderOrFile) _kind.Items.Add("File");
        _kind.SelectedIndex = 0;
        if (metadata.Input == ActionInputKind.FolderOrFile && initialPath != null && File.Exists(initialPath)) _kind.SelectedItem = "File";
        var typeRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 12, 0, 8) };
        typeRow.Controls.Add(new Label { Text = "Input", AutoSize = true, Margin = new Padding(0, 6, 15, 0) }); typeRow.Controls.Add(_kind);
        _kind.Enabled = metadata.Input == ActionInputKind.FolderOrFile;
        layout.Controls.Add(typeRow, 0, 1);
        var pathRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90)); pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.Controls.Add(new Label { Text = "Path", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0); pathRow.Controls.Add(_path, 1, 0);
        var browse = new Button { Text = "Browse…", AutoSize = true }; browse.Click += (_, _) => Browse(); pathRow.Controls.Add(browse, 2, 0);
        layout.Controls.Add(pathRow, 0, 2); layout.Controls.Add(_fullPath, 0, 3);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var run = new Button { Text = "Run", Name = "RunAction", AutoSize = true }; run.Click += (_, _) => AcceptPath();
        buttons.Controls.AddRange([cancel, run]); layout.Controls.Add(buttons, 0, 4); AcceptButton = run; CancelButton = cancel;
        _path.ReloadHistory();
        _path.Text = initialPath ?? _preferences.RecentPaths(_kind.Text == "Folder").FirstOrDefault()
            ?? (_kind.Text == "Folder" ? _preferences.CurrentDirectory() : Path.TrimEndingDirectorySeparator(_preferences.CurrentDirectory()) + Path.DirectorySeparatorChar);
        _path.TextChanged += (_, _) => Preview();
        _kind.SelectedIndexChanged += (_, _) =>
        {
            _path.ReloadHistory();
            _path.Text = _preferences.RecentPaths(_kind.Text == "Folder").FirstOrDefault() ?? _preferences.CurrentDirectory(); Preview();
        };
        SizeChanged += (_, _) => { _fullPath.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 40), 0); description.MaximumSize = _fullPath.MaximumSize; };
        _fullPath.MaximumSize = new Size(ClientSize.Width - 40, 0); Preview(); DarkOwlTheme.Apply(this);
    }

    private void Preview() { _fullPath.Text = _kind.Text + ": " + _path.Text + "\nRecent paths: Ctrl+Del removes the selected history entry."; _tooltips.SetToolTip(_path, _path.Text + "\nCtrl+Del removes this entry from history only."); }
    private void Browse()
    {
        if (_kind.Text == "Folder")
        {
            using var dialog = new FolderBrowserDialog { Description = "Choose the action's folder", UseDescriptionForTitle = true, InitialDirectory = _preferences.CurrentDirectory() };
            if (dialog.ShowDialog(this) == DialogResult.OK) _path.Text = dialog.SelectedPath;
        }
        else
        {
            using var dialog = new OpenFileDialog { Title = "Choose the action's file", InitialDirectory = _preferences.CurrentDirectory(), Filter = "All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) == DialogResult.OK) _path.Text = dialog.FileName;
        }
    }
    // Validate the typed path and remember its directory only after successful user acceptance.
    private void AcceptPath()
    {
        try
        {
            var text = Environment.ExpandEnvironmentVariables(_path.Text.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(text)) throw new FormatException("Enter a full path, or use Browse.");
            var path = Path.GetFullPath(text);
            var folder = _kind.Text == "Folder";
            if (folder ? (!_allowMissingFolder && !Directory.Exists(path)) : !File.Exists(path)) throw new IOException("The selected " + (folder ? "folder" : "file") + " does not exist.");
            if (folder && File.Exists(path)) throw new IOException("The selected path is a file, not a folder.");
            Result = folder ? new(FolderPath: path) : new(FilePath: path);
            try
            {
                var browseDirectory = folder ? path : Path.GetDirectoryName(path)!;
                while (!Directory.Exists(browseDirectory) && Path.GetDirectoryName(browseDirectory) is { } parent) browseDirectory = parent;
                _preferences.RememberDirectory(browseDirectory); _preferences.RememberPath(path, folder);
            }
            catch (Exception ex) { _reportError?.Invoke(ex); }
            DialogResult = DialogResult.OK; Close();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Choose an action input", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    protected override void Dispose(bool disposing) { if (disposing) _tooltips.Dispose(); base.Dispose(disposing); }
}
