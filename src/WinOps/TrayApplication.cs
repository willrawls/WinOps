using System.Diagnostics;

namespace WinOps;

public sealed class TrayApplication : ApplicationContext
{
    private readonly string _directory;
    private readonly LogFile _log;
    private readonly Form _dispatcher = new() { ShowInTaskbar = false };
    private readonly HotkeyWindow _hotkeys = new();
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _status = new("Starting…") { Enabled = false };
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 650 };
    private readonly FileSystemWatcher _watcher;
    private readonly ActionRunner _runner;
    private Dictionary<string, CompiledAction> _actions = new(StringComparer.Ordinal);
    private int _generation;
    private bool _loading;
    private bool _closing;
    private bool _firstLoad = true;

    public TrayApplication(string directory, LogFile log)
    {
        _directory = directory;
        _log = log;
        _ = _dispatcher.Handle;
        _runner = new ActionRunner(log, message => Post(() => NotifyError(message)));
        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add("Open configuration", null, (_, _) => Open(Path.Combine(directory, "WinOps.config")));
        menu.Items.Add("Open actions folder", null, (_, _) => Open(Path.Combine(directory, "Actions")));
        menu.Items.Add("Open log", null, (_, _) => Open(log.Path));
        menu.Items.Add("Open action documentation", null, (_, _) => Open(Path.Combine(directory, "Actions.md")));
        menu.Items.Add("Reload now", null, (_, _) => RequestReload());
        menu.Items.Add("Restart", null, (_, _) =>
        {
            if (_runner.IsBusy) { NotifyError("An action is still running. Restart when it completes."); return; }
            Application.Restart();
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Run at sign-in", null, (_, _) =>
        {
            try
            {
                if (File.Exists(StartupShortcut.ShortcutPath)) StartupShortcut.Uninstall(); else StartupShortcut.Install();
                _log.Write($"Run at sign-in: {File.Exists(StartupShortcut.ShortcutPath)}.");
            }
            catch (Exception ex) { _log.Write("Startup shortcut failed.", ex); NotifyError(ex.Message); }
        });
        var startupItem = (ToolStripMenuItem)menu.Items[menu.Items.Count - 1];
        menu.Opening += (_, _) => startupItem.Checked = File.Exists(StartupShortcut.ShortcutPath);
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        _tray = new NotifyIcon { Text = "WinOps — starting", Icon = SystemIcons.Application, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => Open(log.Path);
        _hotkeys.Pressed += binding =>
        {
            if (_actions.TryGetValue(binding.ActionName, out var action))
                _ = _runner.RunAsync(binding.ActionName, action, HotkeyWindow.GetForegroundWindow());
        };
        _debounce.Tick += async (_, _) => { _debounce.Stop(); await ReloadAsync(); };
        _watcher = new FileSystemWatcher(directory) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName };
        _watcher.Changed += (_, e) => Changed(e.FullPath);
        _watcher.Created += (_, e) => Changed(e.FullPath);
        _watcher.Deleted += (_, e) => Changed(e.FullPath);
        _watcher.Renamed += (_, e) => { Changed(e.OldFullPath); Changed(e.FullPath); };
        _watcher.Error += (_, e) =>
        {
            log.Write("File watcher error; reconciling configuration/actions.", e.GetException());
            Post(RequestReload);
        };
        _watcher.EnableRaisingEvents = true;
        RequestReload();
    }

    private void Changed(string path)
    {
        var relative = Path.GetRelativePath(_directory, path);
        if (relative.Equals("WinOps.config", StringComparison.OrdinalIgnoreCase) ||
            relative.Equals("Actions", StringComparison.OrdinalIgnoreCase) ||
            (string.Equals(Path.GetDirectoryName(relative), "Actions", StringComparison.OrdinalIgnoreCase) &&
             Path.GetExtension(relative).Equals(".cs", StringComparison.OrdinalIgnoreCase)))
            Post(RequestReload);
    }

    private void RequestReload()
    {
        _generation++;
        _debounce.Stop();
        _debounce.Start();
    }

    private async Task ReloadAsync()
    {
        if (_loading || _closing) return;
        _loading = true;
        var generation = _generation;
        try
        {
            using var prepared = await Task.Run(() => PreparedReload.Prepare(_directory, _actions));
            if (_closing || generation != _generation) return;
            _hotkeys.Apply(prepared.Bindings);
            prepared.Commit(_actions);
            _actions = prepared.Actions;
            _status.Text = $"Running — {_hotkeys.Count} hotkey(s)";
            _tray.Text = "WinOps — running";
            _tray.Icon = SystemIcons.Application;
            try { ActionDocumentation.Write(_directory, _actions.Keys, prepared.Bindings); }
            catch (Exception ex) { _log.Write("Hotkeys are active, but Actions.md could not be updated.", ex); NotifyError("Hotkeys are active, but Actions.md could not be updated. See WinOps.log."); }
            _log.Write($"Reload successful: {_hotkeys.Count} hotkey(s), {_actions.Count} action(s), {prepared.ChangedCount} compiled.");
        }
        catch (Exception ex)
        {
            if (_closing || generation != _generation) return;
            _log.Write("Configuration/action reload rejected; previous working configuration retained.", ex);
            _status.Text = _hotkeys.Count == 0 ? "Error — no active hotkeys" : $"Reload failed — {_hotkeys.Count} previous hotkey(s) active";
            _tray.Text = "WinOps — check log";
            _tray.Icon = SystemIcons.Warning;
            NotifyError("Configuration/action reload failed. Previous working hotkeys remain active. See WinOps.log for compiler errors and details.");
            if (_firstLoad) MessageBox.Show(ex.Message + "\n\nFix the files and save; WinOps will retry automatically. Details are in WinOps.log.", "WinOps startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loading = false;
            _firstLoad = false;
            if (!_closing && generation != _generation) { _debounce.Stop(); _debounce.Start(); }
        }
    }

    private void NotifyError(string message)
        => _tray.ShowBalloonTip(8000, "WinOps", message, ToolTipIcon.Error);

    private void Open(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { path }, UseShellExecute = false });
            else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { _log.Write($"Cannot open '{path}'.", ex); NotifyError(ex.Message); }
    }

    private void Post(Action action)
    {
        if (_closing) return;
        try { _dispatcher.BeginInvoke((Action)(() => { if (!_closing) action(); })); }
        catch (InvalidOperationException) { /* The dispatcher is shutting down. */ }
    }

    protected override void ExitThreadCore()
    {
        _closing = true;
        _watcher.Dispose();
        _debounce.Stop();
        _debounce.Dispose();
        _hotkeys.Dispose();
        foreach (var action in _actions.Values) action.Dispose();
        _tray.Visible = false;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Dispose();
        _dispatcher.Dispose();
        _log.Write("WinOps stopped.");
        base.ExitThreadCore();
    }
}
