// Owns an invisible message-only HWND and its exclusive Windows hotkey registrations.
// Registration batches are transactional: partial success is rolled back on failure.
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinOps;

public sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private Dictionary<Hotkey, (int Id, Binding Binding)> _registered = [];
    private readonly Dictionary<Hotkey, int> _temporary = [];
    private readonly System.Windows.Forms.Timer _sequenceTimer = new() { Interval = 50 };
    private HotkeySequenceMatcher _matcher = new([]);
    private int _nextId = 1;
    public event Action<Binding>? Pressed;
    public event Action? CloseRequested;
    public event Action<string>? SequenceFailed;
    public int Count => _registered.Count;
    public IReadOnlySet<Hotkey> OwnedKeys => _registered.Keys.Concat(_temporary.Keys).ToHashSet();

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Caption = "WinOps.Hotkeys", Parent = new nint(-3) });
        _sequenceTimer.Tick += (_, _) => { if (_matcher.Expire(Environment.TickCount64)) CancelSequence(); };
    }

    // Reuse unchanged registrations; release newly acquired IDs if any requested key fails.
    public void Apply(IReadOnlyList<Binding> bindings)
    {
        var keyboard = bindings.Where(binding => binding.Kind == TriggerKind.Hotkey).ToArray();
        var matcher = new HotkeySequenceMatcher(keyboard); // Reject ambiguous prefixes before touching registrations.
        CancelSequence();
        var next = new Dictionary<Hotkey, (int Id, Binding Binding)>();
        var added = new List<int>();
        var errors = new List<string>();
        var committed = false;
        try
        {
            foreach (var group in keyboard.GroupBy(binding => binding.Keys[0]))
            {
                var binding = group.First(); var key = group.Key;
                if (_registered.TryGetValue(key, out var existing))
                    next.Add(key, (existing.Id, binding));
                else
                {
                    var id = NextId(added);
                    if (RegisterHotKey(Handle, id, key.Modifiers | 0x4000, key.VirtualKey))
                    {
                        added.Add(id);
                        next.Add(key, (id, binding));
                    }
                    else
                    {
                        var error = Marshal.GetLastWin32Error();
                        errors.Add($"Cannot register '{binding.Text}' for action '{binding.ActionName}': {new Win32Exception(error).Message} (Windows error {error}). The hotkey may already be in use or reserved.");
                    }
                }
            }
            // Check every subsequent chord now, but release it immediately. Only first chords stay
            // registered while idle; later chords are reserved just for the active sequence window.
            foreach (var key in keyboard.SelectMany(binding => binding.Keys.Skip(1)).Distinct().Where(key => !next.ContainsKey(key) && !_registered.ContainsKey(key)))
            {
                var id = NextId(added);
                if (RegisterHotKey(Handle, id, key.Modifiers | 0x4000, key.VirtualKey)) UnregisterHotKey(Handle, id);
                else
                {
                    var error = Marshal.GetLastWin32Error();
                    var names = string.Join(", ", keyboard.Where(binding => binding.Keys.Contains(key)).Select(binding => $"'{binding.Text}' for action '{binding.ActionName}'").Distinct());
                    errors.Add($"Cannot register sequence key in {names}: {new Win32Exception(error).Message} (Windows error {error}).");
                }
            }
            if (errors.Count != 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
            }
            foreach (var (key, value) in _registered)
                if (!next.ContainsKey(key)) UnregisterHotKey(Handle, value.Id);
            _registered = next;
            _matcher = matcher;
            committed = true;
        }
        finally
        {
            // ID exhaustion or another managed failure must roll back just like a native refusal.
            if (!committed) foreach (var id in added) UnregisterHotKey(Handle, id);
        }
    }

    /// <summary>Validate all chords without disturbing registrations already owned by the running host.</summary>
    public static void CheckAvailable(IEnumerable<Binding> bindings, IReadOnlySet<Hotkey>? owned = null)
    {
        var keyboard = bindings.Where(binding => binding.Kind == TriggerKind.Hotkey).ToArray();
        _ = new HotkeySequenceMatcher(keyboard);
        using var probe = new HotkeyWindow();
        foreach (var group in keyboard.SelectMany(binding => binding.Keys.Select(key => (Key: key, Binding: binding))).GroupBy(item => item.Key))
        {
            if (owned?.Contains(group.Key) == true) continue;
            var id = probe.NextId([]); var key = group.Key;
            if (!RegisterHotKey(probe.Handle, id, key.Modifiers | 0x4000, key.VirtualKey))
                throw new InvalidOperationException($"Cannot register '{group.First().Binding.Text}' for action '{group.First().Binding.ActionName}': {new Win32Exception(Marshal.GetLastWin32Error()).Message}.");
            probe._registered.Add(key, (id, group.First().Binding));
        }
    }

    private void CancelSequence()
    {
        _sequenceTimer.Stop(); _matcher.Reset();
        foreach (var id in _temporary.Values) UnregisterHotKey(Handle, id);
        _temporary.Clear();
    }
    internal void ResetSequence() => CancelSequence();

    private void UpdateSequenceRegistrations()
    {
        if (!_matcher.IsPending) { CancelSequence(); return; }
        try
        {
            var required = _matcher.NextKeys.ToHashSet();
            foreach (var key in _temporary.Keys.Where(key => !required.Contains(key)).ToArray())
            { UnregisterHotKey(Handle, _temporary[key]); _temporary.Remove(key); }
            foreach (var key in required.Where(key => !_registered.ContainsKey(key) && !_temporary.ContainsKey(key)))
            {
                var id = NextId([]);
                if (!RegisterHotKey(Handle, id, key.Modifiers | 0x4000, key.VirtualKey))
                {
                    var error = Marshal.GetLastWin32Error(); var actions = _matcher.PendingActions;
                    CancelSequence();
                    SequenceFailed?.Invoke($"Shortcut sequence for actions [{actions}] canceled: the next chord was claimed by another application ({new Win32Exception(error).Message}).");
                    return;
                }
                _temporary.Add(key, id);
            }
            _sequenceTimer.Start();
        }
        catch (Exception ex)
        {
            var actions = _matcher.PendingActions; CancelSequence();
            SequenceFailed?.Invoke($"Shortcut sequence for actions [{actions}] canceled: {ex.Message}");
        }
    }

    // Avoid active and partially registered IDs when the finite Windows hotkey ID range wraps.
    private int NextId(List<int> added)
    {
        for (var i = 0; i < 0xBFFF; i++)
        {
            var candidate = _nextId++;
            if (_nextId > 0xBFFF) _nextId = 1;
            if (!added.Contains(candidate) && !_registered.Values.Any(v => v.Id == candidate) && !_temporary.ContainsValue(candidate)) return candidate;
        }
        throw new InvalidOperationException("Hotkey identifier space exhausted.");
    }

    // WM_HOTKEY delivers an ID, not a callback pointer. Resolve it against the committed binding table.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0010) { CloseRequested?.Invoke(); return; }
        if (m.Msg == 0x0312)
        {
            var id = m.WParam.ToInt32();
            Hotkey? key = null;
            foreach (var item in _registered) if (item.Value.Id == id) { key = item.Key; break; }
            if (key == null) foreach (var item in _temporary) if (item.Value == id) { key = item.Key; break; }
            if (key is { } stroke)
            {
                var complete = _matcher.Press(stroke, Environment.TickCount64);
                UpdateSequenceRegistrations();
                if (complete != null) Pressed?.Invoke(complete);
            }
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        CancelSequence(); _sequenceTimer.Dispose();
        foreach (var value in _registered.Values) UnregisterHotKey(Handle, value.Id);
        _registered.Clear();
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();
}
