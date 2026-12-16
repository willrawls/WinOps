// Owns an invisible message-only HWND and its exclusive Windows hotkey registrations.
// Registration batches are transactional: partial success is rolled back on failure.
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinOps;

public sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private Dictionary<Hotkey, (int Id, Binding Binding)> _registered = [];
    private int _nextId = 1;
    public event Action<Binding>? Pressed;
    public event Action? CloseRequested;
    public int Count => _registered.Count;

    public HotkeyWindow() => CreateHandle(new CreateParams { Caption = "WinOps.Hotkeys", Parent = new nint(-3) });

    // Reuse unchanged registrations; release newly acquired IDs if any requested key fails.
    public void Apply(IReadOnlyList<Binding> bindings)
    {
        var next = new Dictionary<Hotkey, (int Id, Binding Binding)>();
        var added = new List<int>();
        var errors = new List<string>();
        foreach (var binding in bindings.Where(binding => binding.Kind == TriggerKind.Hotkey))
        {
            if (_registered.TryGetValue(binding.Hotkey, out var existing))
                next.Add(binding.Hotkey, (existing.Id, binding));
            else
            {
                var id = NextId(added);
                if (RegisterHotKey(Handle, id, binding.Hotkey.Modifiers | 0x4000, binding.Hotkey.VirtualKey))
                {
                    added.Add(id);
                    next.Add(binding.Hotkey, (id, binding));
                }
                else
                {
                    var error = Marshal.GetLastWin32Error();
                    errors.Add($"Cannot register '{binding.Text}' for action '{binding.ActionName}': {new Win32Exception(error).Message} (Windows error {error}). The hotkey may already be in use or reserved.");
                }
            }
        }
        if (errors.Count != 0)
        {
            foreach (var id in added) UnregisterHotKey(Handle, id);
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        }
        foreach (var (key, value) in _registered)
            if (!next.ContainsKey(key)) UnregisterHotKey(Handle, value.Id);
        _registered = next;
    }

    // Avoid active and partially registered IDs when the finite Windows hotkey ID range wraps.
    private int NextId(List<int> added)
    {
        for (var i = 0; i < 0xBFFF; i++)
        {
            var candidate = _nextId++;
            if (_nextId > 0xBFFF) _nextId = 1;
            if (!added.Contains(candidate) && !_registered.Values.Any(v => v.Id == candidate)) return candidate;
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
            foreach (var value in _registered.Values)
                if (value.Id == id) { Pressed?.Invoke(value.Binding); break; }
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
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
