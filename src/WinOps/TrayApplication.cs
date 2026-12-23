// Owns tray UI, source watching, dispatch and reload coordination.
// Native triggers and background compilation hand work back to the UI dispatcher before changing controls.
using System.Text.Json;

namespace WinOps;

public sealed class TrayApplication : ApplicationContext
{
    private readonly string _directory;
    private readonly LogFile _log;
    private readonly Form _dispatcher = new() { ShowInTaskbar = false };
    private readonly HotkeyWindow _hotkeys = new();
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _status = new("Starting…") { Enabled = false };
    private readonly ToolStripMenuItem _enabledItem = new("Enabled") { Checked = true };
    private readonly ToolStripMenuItem _actionsMenu = new("Run");
    private readonly ToolStripMenuItem _editMenu = new("Edit");
    private readonly ToolStripMenuItem _editTemplateMenu = new("Templates");
    private readonly ForegroundTracker _foreground = new();
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 650 };
    private readonly System.Windows.Forms.Timer _singleClick = new() { Interval = SystemInformation.DoubleClickTime + 50 };
    private readonly System.Windows.Forms.Timer _scanHealth = new() { Interval = 1000 };
    private string? _lastScanStatus;
    private bool _lastScanComplete;
    private readonly FileSystemWatcher _watcher;
    private readonly ActionRunner _runner;
    private readonly ExecutionGate _execution = new();
    private readonly ErrorNotificationState _errorNotifications = new();
    private readonly Action<string> _openLogAtEnd;
    private Dictionary<string, CompiledAction> _actions = new(StringComparer.Ordinal);
    private IReadOnlyList<Binding> _bindings = [];
    private TriggerSources? _sources;
    private int _generation, _sourceVersion, _reloadCount;
    private long _ignoreClickUntil;
    private bool _loading, _closing;
    private bool _firstLoad = true;
    private bool _prompting;
    private string? _lastError;
    private WorkspaceWindow? _workspace;
    private int _workspaceOpenRequests;
    private string? _workspaceOpenError;

    public TrayApplication(string directory, LogFile log) : this(directory, log, null) { }

    // CI can verify balloon routing without launching an editor; production uses the real file opener.
    internal TrayApplication(string directory, LogFile log, Action<string>? openLogAtEnd)
    {
        _openLogAtEnd = openLogAtEnd ?? (path => FileOpener.OpenAtEnd(path, message => Post(() => log.Warning(message))));
        _directory = directory; _log = log;
        _ = _dispatcher.Handle;
        _execution.SetEnabled(RuntimeState.Load(directory, log).Enabled);
        _runner = new ActionRunner(log, message => Post(() => NotifyError(message)));
        var menu = new ContextMenuStrip { ShowItemToolTips = true };
        _enabledItem.Click += (_, _) => ToggleEnabled();
        var exitItem = menu.Items.Add("Exit", null, (_, _) => ExitThread());
        menu.Items.Add(_enabledItem);
        _actionsMenu.DropDownItems.Add(_status);
        RefreshEditors();
        var newMenu = new ToolStripMenuItem("New");
        foreach (var kind in Enum.GetValues<TriggerKind>().Where(kind => kind != TriggerKind.Unbound))
            newMenu.DropDownItems.Add(NewTriggerDialog.DisplayName(kind), null, (_, _) => NewTrigger(kind));
        // Keep action operations together, in the order shown to users.
        var actionOperations = new ToolStripMenuItem("Actions");
        MenuPlacement.AlignBottom(actionOperations, log.Warning);
        actionOperations.DropDownItems.AddRange([_editTemplateMenu, newMenu, _editMenu, _actionsMenu]);
        var openMenu = new ToolStripMenuItem("Open");
        menu.Items.Add(openMenu);
        openMenu.DropDownItems.Add("Configuration", null, (_, _) => Open(Path.Combine(directory, "WinOps.config")));
        openMenu.DropDownItems.Add("Actions folder", null, (_, _) => Open(Path.Combine(directory, "Actions")));
        openMenu.DropDownItems.Add("Log", null, (_, _) => Open(log.Path));
        openMenu.DropDownItems.Add("Documentation", null, (_, _) => Open(Path.Combine(directory, "README.md")));
        menu.Items.Add(actionOperations);
        menu.Items.Add("Will’s WinOps", null, (_, _) => ShowWorkspace());
        var reloadItem = menu.Items.Add("Reload Now", null, (_, _) => RequestReload());
        var restartItem = menu.Items.Add("Restart", null, (_, _) =>
        {
            if (_runner.IsBusy) { NotifyError("An action is still running. Restart when it completes."); return; }
            Application.Restart();
        });
        var startupItem = new ToolStripMenuItem("Run at login");
        startupItem.Click += (_, _) =>
        {
            try { if (File.Exists(StartupShortcut.ShortcutPath)) StartupShortcut.Uninstall(); else StartupShortcut.Install(); }
            catch (Exception ex) { _log.Error("Startup shortcut failed.", ex); NotifyError(ErrorText.Notification("WinOps error", ex)); }
        };
        menu.Items.Add(startupItem);
        menu.Opening += (_, _) => { _foreground.Capture(); RefreshEditors(); startupItem.Checked = File.Exists(StartupShortcut.ShortcutPath); };
        menu.Items.Remove(startupItem); menu.Items.Remove(_enabledItem); menu.Items.Remove(restartItem); menu.Items.Remove(reloadItem);
        menu.Items.Insert(1, startupItem); menu.Items.Insert(2, _enabledItem);
        menu.Items.Insert(3, restartItem); menu.Items.Insert(4, reloadItem);
        menu.Items.Insert(5, new ToolStripSeparator());
        menu.Items.Remove(exitItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);
        DarkOwlTheme.Apply(menu);
        _tray = new NotifyIcon { Text = "WinOps — starting", Icon = AppIcons.Enabled, ContextMenuStrip = menu, Visible = true };
        _tray.BalloonTipClicked += (_, _) =>
        {
            if (!_errorNotifications.ConsumeLogRequest()) return;
            try { _openLogAtEnd(_log.Path); }
            catch (Exception ex)
            {
                _log.Error("Cannot open the error log.", ex);
                NotifyError(ErrorText.Notification("Cannot open WinOps.log", ex));
            }
        };
        _singleClick.Tick += (_, _) => { _singleClick.Stop(); ShowWorkspace(); };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || Environment.TickCount64 < _ignoreClickUntil) return;
            _singleClick.Stop(); _singleClick.Start();
        };
        _tray.MouseDoubleClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _singleClick.Stop(); _ignoreClickUntil = Environment.TickCount64 + SystemInformation.DoubleClickTime;
            RequestReload();
        };
        _hotkeys.Pressed += binding => Dispatch(binding, new(), _sourceVersion);
        _hotkeys.SequenceFailed += message => { _log.Error(message); NotifyError(ErrorText.Notification("Shortcut sequence canceled", message)); };
        _hotkeys.CloseRequested += ExitThread;
        _debounce.Tick += async (_, _) => { _debounce.Stop(); await ReloadAsync(); };
        _watcher = new FileSystemWatcher(directory) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName };
        _watcher.Changed += (_, e) => Changed(e.FullPath);
        _watcher.Created += (_, e) => Changed(e.FullPath, membershipChanged: true);
        _watcher.Deleted += (_, e) => Changed(e.FullPath, membershipChanged: true);
        _watcher.Renamed += (_, e) => { Changed(e.OldFullPath, membershipChanged: true); Changed(e.FullPath, membershipChanged: true); };
        _watcher.Error += (_, e) => { log.Error("Source/config watcher error; retrying reload.", e.GetException()); Post(RequestReload); };
        _watcher.EnableRaisingEvents = true;
        UpdateStatus(); RequestReload();
        // Start only here, once per process. Reloads and dialogs merely read the accumulated snapshot.
        AutomationShortcuts.Start();
        // Publish scan progress only when it changes, without routine log entries or any repeated scan.
        _scanHealth.Tick += (_, _) =>
        {
            var status = AutomationShortcuts.Status;
            var complete = AutomationShortcuts.Completed;
            if (status != _lastScanStatus || complete != _lastScanComplete)
            { _lastScanStatus = status; _lastScanComplete = complete; WriteStatus(); }
            if (complete) _scanHealth.Stop();
        };
        _scanHealth.Start();
    }

    // Capture trigger input/window identity and check both snapshot version and execution epoch before dispatch.
    private void Dispatch(Binding binding, TriggerEvent trigger, int version)
    {
        var epoch = trigger.Epoch ?? _execution.Epoch;
        if (!_execution.Allows(epoch)) return;
        var foreground = HotkeyWindow.GetForegroundWindow();
        Post(() =>
        {
            if (version != _sourceVersion || !_execution.Allows(epoch) || !_actions.TryGetValue(binding.ActionName, out var action)) return;
            var context = new ActionContext(foreground, message => System.Diagnostics.Trace.WriteLine(message))
            {
                TriggerKind = binding.Kind, FolderPath = binding.Kind == TriggerKind.WatchFolder ? binding.Path : null,
                FilePath = binding.Kind == TriggerKind.WatchFile ? binding.Path : null,
                ChangedPath = trigger.ChangedPath, ChangeType = trigger.ChangeType, Arguments = binding.Arguments
            };
            RunAction(binding.ActionName, action, context, epoch, forcePrompt: false);
        });
    }

    // Rebuild display entries from cached metadata; shortcut text is informational and registers no extra keys.
    private void RefreshActionsMenu()
    {
        while (_actionsMenu.DropDownItems.Count != 0)
        {
            var item = _actionsMenu.DropDownItems[0]; _actionsMenu.DropDownItems.RemoveAt(0);
            if (!ReferenceEquals(item, _status)) item.Dispose();
        }
        foreach (var (name, action) in _actions.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var item = new ToolStripMenuItem(System.Text.RegularExpressions.Regex.Replace(name, "(?<!^)([A-Z])", " $1") + (action.Metadata.Input == ActionInputKind.None ? "" : "…"))
            {
                Tag = name, ToolTipText = action.Metadata.Description, ShowShortcutKeys = true,
                ShortcutKeyDisplayString = string.Join(", ", _bindings
                    .Where(binding => binding.ActionName == name && binding.Kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse)
                    .Select(binding => binding.Text.Replace("Equals", "=", StringComparison.OrdinalIgnoreCase).Replace("OemPlus", "=", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase))
            };
            item.Click += (_, _) =>
            {
                var epoch = _execution.Epoch;
                if (!_execution.Allows(epoch) || !_actions.TryGetValue(name, out var current)) return;
                var calls = _bindings.Where(b => b.ActionName == name && b.Arguments.Count > 0).ToArray();
                if (calls.Select(b => new ActionCall(name, b.Arguments).Text).Distinct(StringComparer.Ordinal).Count() > 1)
                { NotifyError($"Action '{name}' has multiple argument sets. Use its configured trigger to choose one."); return; }
                RunAction(name, current, new ActionContext(_foreground.Capture(), message => System.Diagnostics.Trace.WriteLine(message)) { IsManual = true, Arguments = calls.FirstOrDefault()?.Arguments ?? [] }, epoch, forcePrompt: true);
            };
            _actionsMenu.DropDownItems.Add(item);
        }
        if (_actionsMenu.DropDownItems.Count == 0) _actionsMenu.DropDownItems.Add(new ToolStripMenuItem("No actions loaded") { Enabled = false });
        _actionsMenu.DropDownItems.Add(new ToolStripSeparator());
        _actionsMenu.DropDownItems.Add(_status);
        DarkOwlTheme.Apply(_actionsMenu.DropDown);
        RefreshWorkspace();
    }

    // List editable top-level files independently of compilation success so broken source remains repairable.
    private void RefreshEditors()
    {
        Populate(_editMenu, Path.Combine(_directory, "Actions"));
        Populate(_editTemplateMenu, Path.Combine(_directory, "Templates"));
        void Populate(ToolStripMenuItem menu, string folder)
        {
            while (menu.DropDownItems.Count > 0)
            { var old = menu.DropDownItems[0]; menu.DropDownItems.RemoveAt(0); old.Dispose(); }
            foreach (var file in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.cs", ReferenceEquals(menu, _editTemplateMenu) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase).ToArray() : [])
            {
                var label = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(file), "(?<!^)([A-Z])", " $1");
                var item = new ToolStripMenuItem(label) { Tag = file, ToolTipText = file };
                item.Click += (_, _) => Open(file); menu.DropDownItems.Add(item);
            }
            if (menu.DropDownItems.Count == 0) menu.DropDownItems.Add(new ToolStripMenuItem("No files") { Enabled = false });
            DarkOwlTheme.Apply(menu.DropDown);
        }
    }

    // Prompt only when metadata requires input; watches must supply their paths without interactive dialogs.
    private void RunAction(string name, CompiledAction action, ActionContext context, int epoch, bool forcePrompt)
    {
        if (!_execution.Allows(epoch) || !_actions.ContainsKey(name)) return;
        if (action.Metadata.Input != ActionInputKind.None && (forcePrompt || !ActionInputs.IsSatisfied(action.Metadata.Input, context)))
        {
            if (_prompting) { _log.Warning($"Skipped '{name}': another action input dialog is already open."); return; }
            if (!forcePrompt && context.TriggerKind is TriggerKind.WatchFile or TriggerKind.WatchFolder)
            { _log.Warning($"Skipped '{name}': the watch did not supply the required {action.Metadata.Input} input."); return; }
            _prompting = true;
            try
            {
                var initial = _bindings.FirstOrDefault(b => b.ActionName == name && b.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile)?.Path;
                if (action.Metadata.Input == ActionInputKind.FolderPair)
                {
                    // Reuse the standard wide, history-enabled folder prompt for both inputs.
                    var metadata = action.Metadata with { Input = ActionInputKind.Folder };
                    using var source = new ActionInputDialog(_directory, metadata with { Name = name + " — Source" }, context.Arguments.FirstOrDefault(), ex => _log.Error("Could not remember source folder.", ex));
                    if (source.ShowDialog() != DialogResult.OK || source.Result?.FolderPath == null) return;
                    using var destination = new ActionInputDialog(_directory, metadata with { Name = name + " — Destination" }, context.Arguments.Skip(1).FirstOrDefault(), ex => _log.Error("Could not remember destination folder.", ex), allowMissingFolder: true);
                    if (destination.ShowDialog() != DialogResult.OK || destination.Result?.FolderPath == null) return;
                    context = context with { Arguments = [source.Result.FolderPath, destination.Result.FolderPath] };
                }
                else
                {
                    using var input = new ActionInputDialog(_directory, action.Metadata, initial, ex => _log.Error("Could not remember action input directory.", ex));
                    if (input.ShowDialog() != DialogResult.OK || input.Result == null) return;
                    context = ActionInputs.Apply(context, input.Result);
                }
            }
            finally { _prompting = false; }
        }
        if (!_execution.Allows(epoch) || !_actions.ContainsKey(name)) return;
        context = context with
        {
            Notify = message => Post(() => NotifyInformation(name, message)),
            ReviewCopy = preview => (IReadOnlyList<string>?)_dispatcher.Invoke((Func<IReadOnlyList<string>?>)(() =>
            {
                if (!_execution.Allows(epoch) || _closing) return null;
                using var dialog = new CopyPreviewDialog(preview, reportWarning: message => _log.Warning($"[{name}] {message}"));
                var result = dialog.ShowDialog(_workspace is { Visible: true } ? _workspace : null);
                return result == DialogResult.OK && _execution.Allows(epoch) && !_closing ? dialog.SelectedPaths : null;
            })),
            CopyText = text => _dispatcher.Invoke((Action)(() => Clipboard.SetText(text)))
        };
        _ = _runner.RunAsync(name, action, context, () => _execution.Allows(epoch) && Volatile.Read(ref _actions).ContainsKey(name));
    }

    private void ToggleEnabled()
    {
        try
        {
            if (_execution.Enabled)
            {
                _execution.SetEnabled(false); _sources?.SetEnabled(false); _hotkeys.Apply([]);
            }
            else
            {
                _hotkeys.Apply(_bindings.Where(b => b.Kind == TriggerKind.Hotkey).ToArray());
                _execution.SetEnabled(true); _sources?.SetEnabled(true);
            }
            try { new RuntimeState(_execution.Enabled).Save(_directory); }
            catch (Exception ex) { _log.Error("Enabled/stopped state could not be saved.", ex); NotifyError("The toggle took effect, but could not be saved for the next startup."); }
            UpdateStatus(); WriteStatus();
        }
        catch (Exception ex) { _log.Error("Cannot enable WinOps.", ex); NotifyError(ErrorText.Notification("WinOps error", ex)); }
    }

    private void NewTrigger(TriggerKind kind)
    {
        if (kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse)
        {
            BindingEditorDialog? shared = null;
            using (shared = new BindingEditorDialog(_directory, new ConfigurationRow(0, "", "", "", null, null), _actions.Values.Select(action => action.Metadata), binding =>
            {
                NewTriggerService.Add(_directory, binding, shared!.NewActionName, shared.NewActionTemplate,
                    future => HotkeyWindow.CheckAvailable(future, _hotkeys.OwnedKeys));
            }, creating: true, initialKind: kind, availability: binding => KeyAvailability.Check(_directory, binding, _bindings, _hotkeys.OwnedKeys)))
            {
                if (shared.ShowDialog(_workspace is { Visible: true } ? _workspace : null) != DialogResult.OK) return;
                RequestReload();
                if (shared.NewActionName is { } name) Open(Path.Combine(_directory, "Actions", name + ".cs"));
            }
            return;
        }
        using var dialog = new NewTriggerDialog(_directory, kind, future =>
        {
            HotkeyWindow.CheckAvailable(future, _hotkeys.OwnedKeys);
            using var sources = new TriggerSources(future, _directory, (_, _) => { }, _log.Warning, () => _execution.Epoch);
        }, ex => _log.Error("New trigger validation failed.", ex), binding => KeyAvailability.Check(_directory, binding, _bindings, _hotkeys.OwnedKeys));
        if (dialog.ShowDialog() != DialogResult.OK) return;
        RequestReload();
        if (dialog.CreatedActionPath != null) Open(dialog.CreatedActionPath);
    }

    private void Changed(string path, bool membershipChanged = false)
    {
        var relative = Path.GetRelativePath(_directory, path);
        var disabled = Path.Combine("Actions", "Disabled");
        if (relative.Equals(disabled, StringComparison.OrdinalIgnoreCase) || relative.StartsWith(disabled + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            // Membership changes can disable/restore configured names; source-content edits are ignored.
            if (membershipChanged && (relative.Equals(disabled, StringComparison.OrdinalIgnoreCase) || Path.GetExtension(relative).Equals(".cs", StringComparison.OrdinalIgnoreCase))) Post(RequestReload);
            return;
        }
        if (relative.Equals("WinOps.config", StringComparison.OrdinalIgnoreCase) || relative.Equals("Actions", StringComparison.OrdinalIgnoreCase) ||
            (string.Equals(Path.GetDirectoryName(relative), "Actions", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(relative).Equals(".cs", StringComparison.OrdinalIgnoreCase)))
            Post(RequestReload);
    }
    private void RequestReload() { _hotkeys.ResetSequence(); _generation++; _debounce.Stop(); _debounce.Start(); }

    // Prepare off-thread, commit trigger registrations and assemblies together, then regenerate the public catalog.
    private async Task ReloadAsync()
    {
        if (_loading || _closing) return;
        _loading = true;
        var generation = _generation;
        try
        {
            RemoveDisabledActions();
            using var prepared = await Task.Run(() => PreparedReload.Prepare(_directory, _actions));
            if (_closing || generation != _generation) return;
            var version = _sourceVersion + 1;
            TriggerSources? sources = new(prepared.Bindings, _directory, (binding, trigger) => Dispatch(binding, trigger, version), _log.Warning, () => _execution.Epoch,
                prepared.Actions.ToDictionary(pair => pair.Key, pair => pair.Value.Metadata.Watch?.Interval ?? TimeSpan.Zero));
            try
            {
                _hotkeys.Apply(_execution.Enabled ? prepared.Bindings.Where(b => b.Kind == TriggerKind.Hotkey).ToArray() : []);
                prepared.Commit(_actions);
                _sources?.Dispose();
                _sources = sources; sources = null;
                _actions = prepared.Actions; _bindings = prepared.Bindings; _sourceVersion = version;
                _sources.SetEnabled(_execution.Enabled);
            }
            finally { sources?.Dispose(); }
            _lastError = null; _reloadCount++;
            RefreshActionsMenu();
            UpdateStatus();
            try { ActionDocumentation.Write(_directory, _actions.Values.Select(a => a.Metadata), _bindings); }
            catch (Exception ex) { _log.Error("Triggers are loaded, but Actions.md could not be updated.", ex); NotifyError("Actions.md could not be updated. See WinOps.log."); }
            WriteStatus();
        }
        catch (Exception ex)
        {
            if (_closing || generation != _generation) return;
            _lastError = ex.Message;
            _log.Error("Configuration/action reload rejected; previous working configuration retained.", ex);
            UpdateStatus(); WriteStatus();
            NotifyError(ErrorText.Notification("Reload failed", ex));
            if (_firstLoad) MessageBox.Show(ex.Message + "\n\nFix the files and save; WinOps retries automatically. See WinOps.log.", "WinOps startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loading = false; _firstLoad = false;
            if (!_closing && generation != _generation) { _debounce.Stop(); _debounce.Start(); }
        }
    }

    // Archiving is an explicit stop instruction and takes effect even if another action fails compilation.
    private void RemoveDisabledActions()
    {
        var disabled = ActionFiles.DisabledNames(_directory);
        var removed = _actions.Where(pair => disabled.Contains(pair.Key)).ToArray();
        if (removed.Length == 0) return;
        // Explicitly archiving an action takes effect even if another source fails compilation.
        var bindings = _bindings.Where(binding => !disabled.Contains(binding.ActionName)).ToArray();
        _hotkeys.Apply(_execution.Enabled ? bindings.Where(binding => binding.Kind == TriggerKind.Hotkey).ToArray() : []);
        _sources?.ExcludeActions(disabled);
        _bindings = bindings;
        _actions = _actions.Where(pair => !disabled.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var pair in removed) pair.Value.Dispose();
        RefreshActionsMenu(); UpdateStatus(); WriteStatus();
        try { ActionDocumentation.Write(_directory, _actions.Values.Select(action => action.Metadata), _bindings); }
        catch (Exception ex) { _log.Error("Disabled actions were removed, but Actions.md could not be updated.", ex); }
    }

    private void UpdateStatus()
    {
        _enabledItem.Checked = _execution.Enabled; _enabledItem.Text = _execution.Enabled ? "Enabled" : "Stopped";
        _actionsMenu.Enabled = true;
        foreach (var item in _actionsMenu.DropDownItems.OfType<ToolStripMenuItem>().Where(item => item.Tag is string)) item.Enabled = _execution.Enabled;
        _status.Text = $"{_bindings.Count(binding => binding.HasTrigger)} trigger(s)" + (_lastError == null ? "" : " — reload failed");
        _tray.Text = !_execution.Enabled ? "WinOps — stopped" : _lastError == null ? "WinOps — enabled" : "WinOps — check log";
        _tray.Icon = !_execution.Enabled ? AppIcons.Stopped : _lastError == null ? AppIcons.Enabled : AppIcons.Warning;
        RefreshWorkspace();
    }
    // One reusable modeless window. Its Run command uses the same menu entry as tray execution.
    internal void ShowWorkspace()
    {
        _workspaceOpenRequests++;
        try
        {
            if (_workspace == null || _workspace.IsDisposed)
            {
                _workspace = new WorkspaceWindow(_directory, Open, name =>
                {
                    _actionsMenu.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(item => (string?)item.Tag == name)?.PerformClick();
                }, NewTrigger, RequestReload, ToggleEnabled, message => _log.Warning(message), (snapshot, row, replacement) =>
                {
                    ConfigurationEditor.Save(_directory, snapshot, row, replacement, _actions, future => HotkeyWindow.CheckAvailable(future, _hotkeys.OwnedKeys));
                    RequestReload();
                }, _log.Clear, Clipboard.SetText, (candidate, line) => KeyAvailability.Check(_directory, candidate, _bindings, _hotkeys.OwnedKeys, line));
                _workspace.VisibleChanged += (_, _) => WriteStatus();
            }
            RefreshWorkspace(); _workspace.OpenWorkspace(); _workspaceOpenError = null;
        }
        catch (Exception ex)
        {
            _workspaceOpenError = ErrorText.Message(ex); _log.Error("Cannot open Will’s WinOps workspace.", ex);
            NotifyError(ErrorText.Notification("Cannot open Will’s WinOps", ex));
        }
        WriteStatus();
    }
    private void RefreshWorkspace() => _workspace?.RefreshWorkspace(_actions.Values.Select(a => a.Metadata), _bindings, _execution.Enabled);
    // Publish a compact machine-local health snapshot; this file is excluded from source-trigger loops.
    private void WriteStatus()
    {
        try
        {
            var path = Path.Combine(_directory, "WinOps.status.json");
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new { Enabled = _execution.Enabled, ReloadCount = _reloadCount, BindingCount = _bindings.Count(binding => binding.HasTrigger), UnboundActionCount = _bindings.Where(binding => !binding.HasTrigger).Select(binding => binding.ActionName).Distinct(StringComparer.Ordinal).Count(), LastError = _lastError, ProcessId = Environment.ProcessId,
                StartupScanCompleted = AutomationShortcuts.Completed, StartupScanStatus = AutomationShortcuts.Status, StartupScanEntryCount = AutomationShortcuts.EntryCount,
                WorkspaceOpenRequests = _workspaceOpenRequests, WorkspaceVisible = _workspace?.NativeVisible == true, WorkspaceOpenError = _workspaceOpenError }), new System.Text.UTF8Encoding(false));
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception ex) { _log.Warning($"Could not update runtime status: {ex.Message}"); }
    }
    private void NotifyError(string message)
    {
        _errorNotifications.ErrorShown();
        _tray.ShowBalloonTip(8000, "WinOps", message, ToolTipIcon.Error);
    }
    private void NotifyInformation(string title, string message)
    {
        _errorNotifications.InformationShown();
        _tray.ShowBalloonTip(5000, title, message, ToolTipIcon.Info);
    }
    private void Open(string path)
    {
        try { FileOpener.Open(path, message => Post(() => _log.Warning(message))); }
        catch (Exception ex) { _log.Error($"Cannot open '{path}'.", ex); NotifyError(ErrorText.Notification("WinOps error", ex)); }
    }
    // Marshal UI work and ignore callbacks after shutdown has begun.
    private void Post(Action action)
    {
        if (_closing) return;
        try { _dispatcher.BeginInvoke((Action)(() => { if (!_closing) action(); })); }
        catch (InvalidOperationException) { }
    }
    // Stop new dispatch first, then release watchers, native registrations, icons and action assemblies.
    protected override void ExitThreadCore()
    {
        _closing = true; _execution.SetEnabled(false); _sources?.Dispose(); _watcher.Dispose(); _foreground.Dispose();
        _debounce.Stop(); _debounce.Dispose(); _singleClick.Stop(); _singleClick.Dispose(); _hotkeys.Dispose();
        _scanHealth.Stop(); _scanHealth.Dispose();
        _workspace?.Shutdown(); _workspace?.Dispose();
        foreach (var action in _actions.Values) action.Dispose();
        _tray.Visible = false; _tray.ContextMenuStrip?.Dispose(); _tray.Dispose(); _dispatcher.Dispose();
        _log.Shutdown("WinOps stopped.");
        base.ExitThreadCore();
    }
}
