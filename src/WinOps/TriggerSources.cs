// Owns mouse hooks, filesystem events and polling watches for a committed snapshot.
// Disabled/stopped actions and host-generated output must not feed back into execution.
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinOps;

public sealed record TriggerEvent(string? ChangedPath = null, WatcherChangeTypes? ChangeType = null, int? Epoch = null);

/// <summary>Prepared inactive, then activated only after the reload commits.</summary>
public sealed class TriggerSources : IDisposable
{
    private readonly List<WatchedPath> _watches = [];
    private readonly List<PollingWatch> _polls = [];
    private readonly MouseHook? _mouse;
    private readonly Action<Binding, TriggerEvent> _dispatch;
    private readonly Func<int> _epoch;
    private volatile bool _enabled;
    private HashSet<string> _excludedActions = new(StringComparer.Ordinal);
    private bool _disposed;

    public TriggerSources(IEnumerable<Binding> bindings, string hostDirectory, Action<Binding, TriggerEvent> dispatch, Action<string> warn, Func<int> epoch,
        IReadOnlyDictionary<string, TimeSpan>? intervals = null)
    {
        _dispatch = dispatch;
        _epoch = epoch;
        try
        {
            var mouse = bindings.Where(b => b.Kind == TriggerKind.HotkeyMouse).ToArray();
            if (mouse.Length != 0)
            {
                try
                {
                _mouse = new MouseHook((button, modifiers, isDown) =>
                {
                    if (!_enabled) return;
                    foreach (var binding in mouse)
                        if (!_excludedActions.Contains(binding.ActionName) && binding.Mouse!.Matches(modifiers, button, isDown)) _dispatch(binding, new());
                }, warn);
                }
                catch (Exception ex)
                {
                    var names = string.Join(", ", mouse.Select(binding => binding.ActionName).Distinct(StringComparer.Ordinal));
                    throw new InvalidOperationException($"Loading mouse triggers for actions [{names}]: {ErrorText.Message(ex)}", ex);
                }
            }
            foreach (var binding in bindings.Where(b => b.Kind is TriggerKind.WatchFile or TriggerKind.WatchFolder))
            {
                try
                {
                    var interval = intervals?.GetValueOrDefault(binding.ActionName) ?? TimeSpan.Zero;
                    if (interval > TimeSpan.Zero) _polls.Add(new PollingWatch(binding, hostDirectory, interval, () => _enabled, epoch, dispatch, warn));
                    else _watches.Add(new WatchedPath(binding, hostDirectory, () => _enabled, epoch, dispatch, warn));
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"Loading {binding.Kind} for action '{binding.ActionName}' ('{binding.Text}'): {ErrorText.Message(ex)}", ex);
                }
            }
        }
        catch { Dispose(); throw; }
    }

    // Clear old event baselines/pending changes so stopped activity cannot replay on resume.
    public void SetEnabled(bool value)
    {
        _enabled = value;
        foreach (var watch in _watches) watch.Clear();
        foreach (var poll in _polls) poll.SetEnabled(value);
    }

    // Release archived-action watches immediately without requiring another successful full reload.
    public void ExcludeActions(HashSet<string> names)
    {
        _excludedActions = new HashSet<string>(names, StringComparer.Ordinal);
        _watches.RemoveAll(watch =>
        {
            if (!names.Contains(watch.ActionName)) return false;
            watch.Dispose(); return true;
        });
        _polls.RemoveAll(watch =>
        {
            if (!names.Contains(watch.ActionName)) return false;
            watch.Dispose(); return true;
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enabled = false;
        _mouse?.Dispose();
        foreach (var watch in _watches) watch.Dispose();
        foreach (var poll in _polls) poll.Dispose();
    }

    private sealed class PollingWatch : IDisposable
    {
        private sealed record Stamp(bool Folder, long Length, long Modified);
        private sealed record Snapshot(bool Exists, Dictionary<string, Stamp> Entries);
        private readonly object _gate = new();
        private readonly Binding _binding;
        private readonly string _hostDirectory;
        private readonly TimeSpan _interval;
        private readonly Func<bool> _enabled;
        private readonly Func<int> _epoch;
        private readonly Action<Binding, TriggerEvent> _dispatch;
        private readonly Action<string> _warn;
        private readonly System.Threading.Timer _timer;
        private Snapshot? _previous;
        private bool _disposed;
        private int _checking;
        private string? _lastError;
        public string ActionName => _binding.ActionName;

        public PollingWatch(Binding binding, string hostDirectory, TimeSpan interval, Func<bool> enabled, Func<int> epoch,
            Action<Binding, TriggerEvent> dispatch, Action<string> warn)
        {
            _binding = binding; _hostDirectory = hostDirectory; _interval = interval; _enabled = enabled;
            _epoch = epoch; _dispatch = dispatch; _warn = warn;
            _timer = new System.Threading.Timer(_ => Check());
        }
        public void SetEnabled(bool value)
        {
            lock (_gate)
            {
                if (_disposed) return;
                _timer.Change(Timeout.Infinite, Timeout.Infinite); _previous = null;
                if (!value) return;
                try { _previous = Read(); _lastError = null; }
                catch (Exception ex) { Report(ex); }
                _timer.Change(_interval, _interval);
            }
        }
        private Snapshot Read()
        {
            // Snapshot metadata rather than contents: ordinary polling should be cheap and read-only.
            var path = _binding.Path!;
            var entries = new Dictionary<string, Stamp>(StringComparer.OrdinalIgnoreCase);
            if (_binding.Kind == TriggerKind.WatchFile)
            {
                var file = new FileInfo(path);
                if (!file.Exists || IsHostOutput(path, _hostDirectory)) return new(false, entries);
                entries[path] = new(false, file.Length, file.LastWriteTimeUtc.Ticks); return new(true, entries);
            }
            var folder = new DirectoryInfo(path);
            if (!folder.Exists) return new(false, entries);
            foreach (var item in folder.EnumerateFileSystemInfos().OrderBy(item => item.FullName, StringComparer.OrdinalIgnoreCase))
            {
                if (IsHostOutput(item.FullName, _hostDirectory)) continue;
                entries[item.FullName] = new(item is DirectoryInfo, item is FileInfo file ? file.Length : 0, item.LastWriteTimeUtc.Ticks);
            }
            return new(true, entries);
        }
        private void Check()
        {
            // Timer callbacks can overlap. Only one comparison may advance this watch's baseline at a time.
            if (!_enabled() || Interlocked.CompareExchange(ref _checking, 1, 0) != 0) return;
            var epoch = _epoch();
            try
            {
                var current = Read(); Snapshot? previous;
                lock (_gate)
                {
                    // Stop/resume can happen during disk I/O; reject results from the old execution epoch.
                    if (_disposed || !_enabled() || _epoch() != epoch) return;
                    previous = _previous; _previous = current; _lastError = null;
                }
                if (previous == null) return;
                // Coalesce into one invocation; folder actions can enumerate to discover every changed child.
                var added = current.Entries.Keys.FirstOrDefault(path => !previous.Entries.ContainsKey(path));
                var removed = previous.Entries.Keys.FirstOrDefault(path => !current.Entries.ContainsKey(path));
                var modified = current.Entries.FirstOrDefault(item => previous.Entries.TryGetValue(item.Key, out var before) && before != item.Value).Key;
                if (previous.Exists == current.Exists && added == null && removed == null && modified == null) return;
                var change = previous.Exists != current.Exists ? (current.Exists ? WatcherChangeTypes.Created : WatcherChangeTypes.Deleted)
                    : added != null ? WatcherChangeTypes.Created : removed != null ? WatcherChangeTypes.Deleted : WatcherChangeTypes.Changed;
                if (_enabled() && _epoch() == epoch) _dispatch(_binding, new(added ?? removed ?? modified ?? _binding.Path, change, epoch));
            }
            catch (Exception ex) { Report(ex); }
            finally { Interlocked.Exchange(ref _checking, 0); }
        }
        private void Report(Exception ex)
        {
            if (_lastError == ex.Message) return;
            _lastError = ex.Message; _warn($"Polling '{_binding.Path}' failed: {ex.Message}");
        }
        public void Dispose() { lock (_gate) { _disposed = true; _timer.Dispose(); _previous = null; } }
    }

    private sealed class WatchedPath : IDisposable
    {
        public string ActionName { get; }
        private readonly object _gate = new();
        private readonly FileSystemWatcher _watcher;
        private readonly System.Threading.Timer _timer;
        private TriggerEvent? _pending;
        private int _pendingEpoch;
        private bool _disposed;

        public WatchedPath(Binding binding, string hostDirectory, Func<bool> enabled, Func<int> epoch,
            Action<Binding, TriggerEvent> dispatch, Action<string> warn)
        {
            ActionName = binding.ActionName;
            var path = binding.Path!;
            _timer = new System.Threading.Timer(_ =>
            {
                TriggerEvent? pending;
                int pendingEpoch;
                lock (_gate) { pending = _pending; pendingEpoch = _pendingEpoch; _pending = null; }
                if (pending != null && enabled() && epoch() == pendingEpoch) dispatch(binding, pending with { Epoch = pendingEpoch });
            });
            try
            {
                _watcher = new FileSystemWatcher(binding.Kind == TriggerKind.WatchFolder ? path : Path.GetDirectoryName(path)!)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
            }
            catch { _timer.Dispose(); throw; }
            void Changed(string changedPath, WatcherChangeTypes type, string? oldPath = null)
            {
                if (!enabled() || IsHostOutput(changedPath, hostDirectory)) return;
                if (binding.Kind == TriggerKind.WatchFile && !path.Equals(changedPath, StringComparison.OrdinalIgnoreCase) &&
                    !path.Equals(oldPath, StringComparison.OrdinalIgnoreCase)) return;
                lock (_gate)
                {
                    if (_disposed) return;
                    _pending = new(changedPath, type);
                    _pendingEpoch = epoch();
                    _timer.Change(350, Timeout.Infinite);
                }
            }
            _watcher.Created += (_, e) => Changed(e.FullPath, e.ChangeType);
            _watcher.Changed += (_, e) => Changed(e.FullPath, e.ChangeType);
            _watcher.Deleted += (_, e) => Changed(e.FullPath, e.ChangeType);
            _watcher.Renamed += (_, e) => Changed(e.FullPath, e.ChangeType, e.OldFullPath);
            _watcher.Error += (_, e) => warn($"Watch '{path}' lost events or became unavailable: {e.GetException().Message}");
            try { _watcher.EnableRaisingEvents = true; }
            catch { _timer.Dispose(); _watcher.Dispose(); throw; }
        }

        public void Clear() { lock (_gate) { _pending = null; if (!_disposed) _timer.Change(Timeout.Infinite, Timeout.Infinite); } }
        public void Dispose()
        {
            lock (_gate) { _disposed = true; _pending = null; _timer.Dispose(); }
            _watcher.Dispose();
        }
    }

    // Exclude status, logs and generated docs from host-folder watches to prevent self-trigger loops.
    private static bool IsHostOutput(string path, string directory)
    {
        if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(directory), StringComparison.OrdinalIgnoreCase)) return false;
        var name = Path.GetFileName(path);
        return name.StartsWith("WinOps.log", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("WinOps.state.json", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("WinOps.status.json", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("WinOps.dialogs.json", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Actions.md", StringComparison.OrdinalIgnoreCase) || name.Equals("Actions.md.tmp", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class MouseHook : IDisposable
{
    private readonly HookProc _callback;
    private nint _handle;
    public MouseHook(Action<string, uint, Func<uint, bool>> dispatch, Action<string> warn)
    {
        _callback = (code, message, data) =>
        {
            // Low-level hook callbacks must return promptly. Dispatch queues work; it must not execute action code here.
            if (code >= 0)
            {
                try
                {
                    var button = message.ToInt32() switch
                    {
                        0x201 => "LeftClick", 0x204 => "RightClick", 0x207 => "MiddleClick",
                        0x20B => ((Marshal.ReadInt32(data, 8) >> 16) & 0xFFFF) == 1 ? "XButton1" : "XButton2", _ => null
                    };
                    if (button != null)
                    {
                        // Sample modifier state only for a mouse-button event, without recording keyboard input.
                        uint modifiers = 0;
                        if (IsDown(0x12)) modifiers |= 1;
                        if (IsDown(0x11)) modifiers |= 2;
                        if (IsDown(0x10)) modifiers |= 4;
                        if (IsDown(0x5B) || IsDown(0x5C)) modifiers |= 8;
                        dispatch(button, modifiers, IsDown);
                    }
                }
                catch (Exception ex) { warn($"Mouse trigger error: {ex.Message}"); }
            }
            return CallNextHookEx(_handle, code, message, data); // Never swallow the user's click.
        };
        // WH_MOUSE_LL observes clicks. Keep the delegate rooted for the complete native hook lifetime.
        _handle = SetWindowsHookEx(14, _callback, GetModuleHandle(null), 0);
        if (_handle == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot install mouse trigger hook.");
    }

    private static bool IsDown(uint key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;
    public void Dispose() { if (_handle != 0) { UnhookWindowsHookEx(_handle); _handle = 0; } }
    private delegate nint HookProc(int code, nint message, nint data);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookEx(int type, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? module);
}
