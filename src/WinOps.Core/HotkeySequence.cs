namespace WinOps;

/// <summary>One set of modifiers followed by one to three regular keys, applied on every step.</summary>
public static class HotkeySequence
{
    public static IReadOnlyList<Hotkey> Parse(string text)
    {
        var tokens = text.Split('+', StringSplitOptions.TrimEntries);
        var modifierCount = tokens.TakeWhile(IsModifier).Count();
        var count = tokens.Length - modifierCount;
        if (modifierCount == 0 || count is < 1 or > 3 || tokens.Any(string.IsNullOrEmpty))
            throw new FormatException($"Invalid hotkey sequence '{text}': use modifiers followed by one to three keys, for example Ctrl+Shift+Alt+1+R.");
        var modifiers = string.Join('+', tokens.Take(modifierCount));
        // Reuse single-chord validation for aliases, duplicate modifiers, supported keys and reserved F12.
        return Array.AsReadOnly(tokens.Skip(modifierCount).Select(key => Hotkey.Parse(modifiers + "+" + key)).ToArray());
    }

    private static bool IsModifier(string token) => token.ToUpperInvariant() is "CTRL" or "CONTROL" or "ALT" or "SHIFT" or "WIN" or "WINDOWS";
    public static bool IsPrefix(IReadOnlyList<Hotkey> first, IReadOnlyList<Hotkey> second)
        => first.Count <= second.Count && first.Select((key, index) => key == second[index]).All(equal => equal);
}

/// <summary>Pure sequence recognition. Times are monotonic milliseconds supplied by the caller.</summary>
public sealed class HotkeySequenceMatcher
{
    public const int TimeoutMilliseconds = 1500;
    private readonly Binding[] _bindings;
    private List<(Binding Binding, int Next)> _pending = [];
    private long _deadline;
    public bool IsPending => _pending.Count > 0;
    public IReadOnlyList<Hotkey> NextKeys => _pending.Select(item => item.Binding.Keys[item.Next]).Distinct().ToArray();
    public string PendingActions => string.Join(", ", _pending.Select(item => item.Binding.ActionName).Distinct());

    public HotkeySequenceMatcher(IEnumerable<Binding> bindings)
    {
        _bindings = bindings.Where(b => b.Kind == TriggerKind.Hotkey)
            .Select(b => b with { Sequence = Array.AsReadOnly(b.Keys.ToArray()), Arguments = Array.AsReadOnly(b.Arguments.ToArray()) }).ToArray();
        if (_bindings.Any(binding => binding.Keys.Count is < 1 or > 3 || binding.Keys.Any(key => key.Modifiers != binding.Keys[0].Modifiers)))
            throw new FormatException("A shortcut sequence requires one to three keys with identical modifiers on every step.");
        for (var i = 0; i < _bindings.Length; i++)
            for (var j = 0; j < i; j++)
                if (BindingConflicts.Overlap(_bindings[i], _bindings[j]))
                    throw new FormatException($"Ambiguous shortcut prefix: '{_bindings[i].Text}' ({_bindings[i].ActionName}) and '{_bindings[j].Text}' ({_bindings[j].ActionName}).");
    }

    public void Reset() { _pending.Clear(); _deadline = 0; }
    public bool Expire(long now)
    {
        if (!IsPending || now < _deadline) return false;
        Reset(); return true;
    }

    // A native MOD_NOREPEAT registration suppresses repeats before they arrive. The explicit flag
    // also lets other callers and pure tests distinguish a held key from another physical press.
    public Binding? Press(Hotkey key, long now, bool isRepeat = false)
    {
        Expire(now);
        if (isRepeat) return null;
        var matches = _pending.Where(item => item.Binding.Keys[item.Next] == key)
            .Select(item => (item.Binding, Next: item.Next + 1)).ToList();
        if (matches.Count == 0)
            matches = _bindings.Where(b => b.Keys[0] == key).Select(b => (Binding: b, Next: 1)).ToList();
        Reset();
        if (matches.FirstOrDefault(item => item.Next == item.Binding.Keys.Count).Binding is { } complete) return complete;
        _pending = matches;
        if (IsPending) _deadline = checked(now + TimeoutMilliseconds);
        return null;
    }
}
