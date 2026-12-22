namespace WinOps;

/// <summary>A visual shortcut builder. Clicking a key edits configuration; it never injects input.</summary>
public sealed class ShortcutKeyboard : UserControl
{
    private readonly Dictionary<string, List<CheckBox>> _keys = new(StringComparer.Ordinal);
    private readonly Label _selected = new() { Name = "SelectedShortcut", AutoSize = true, Anchor = AnchorStyles.Left };
    private bool _updating;
    private string? _selectedKey;
    private uint _modifiers = 3; // Preserve WinOps' Ctrl+Alt default; these are RegisterHotKey modifier flags.
    private readonly Font _keyboardFont;
    public event Action? SelectionChanged;

    /// <summary>Null means no regular key, which is valid only for a modifier+mouse trigger.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? SelectedKey { get => _selectedKey; set => SelectKey(value); }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public uint Modifiers { get => _modifiers; set { _modifiers = value & 15; RefreshSelection(); SelectionChanged?.Invoke(); } }
    public string GestureText => string.Join('+', ModifierNames().Concat(_selectedKey == null ? [] : new[] { _selectedKey }));

    public ShortcutKeyboard()
    {
        // Percentage grids must not AutoSize to every button's preferred width, or the keyboard grows offscreen.
        _keyboardFont = new Font(Font.FontFamily, Math.Max(1, Font.SizeInPoints - 1), Font.Style, GraphicsUnit.Point);
        Font = _keyboardFont;
        Name = "ShortcutKeyboard"; Dock = DockStyle.Top; AutoSize = false; Height = 430; AutoScaleMode = AutoScaleMode.Inherit;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 36, 236, 116 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        var selection = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        selection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        selection.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var clear = new Button { Name = "ClearKey", Text = "Clear", AutoSize = true, AccessibleName = "Clear selected regular key" };
        clear.Click += (_, _) => SelectKey(null);
        selection.Controls.Add(_selected, 0, 0); selection.Controls.Add(clear, 1, 0); layout.Controls.Add(selection);

        // Thirty width units preserve the familiar staggered US QWERTY shape while resizing with the dialog.
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 81)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
        var keyboard = Grid(30, 7);
        // Align the extended function row directly above its F1-F12 counterparts; leave Esc's column blank.
        for (var i = 0; i < 12; i++)
        {
            var extended = Key("F" + (i + 13), "F" + (i + 13));
            keyboard.Controls.Add(extended, 2 + i * 2, 0); keyboard.SetColumnSpan(extended, 2);
        }
        AddRow(0, ("Escape", "Esc", 2), ("F1", "F1", 2), ("F2", "F2", 2), ("F3", "F3", 2), ("F4", "F4", 2), ("F5", "F5", 2), ("F6", "F6", 2), ("F7", "F7", 2), ("F8", "F8", 2), ("F9", "F9", 2), ("F10", "F10", 2), ("F11", "F11", 2), ("F12", "F12", 2), ("PrintScreen", "PrtSc", 2), ("Pause", "Pause", 2));
        AddRow(1, ("Backtick", "` ~", 2), ("1", "1 !", 2), ("2", "2 @", 2), ("3", "3 #", 2), ("4", "4 $", 2), ("5", "5 %", 2), ("6", "6 ^", 2), ("7", "7 &", 2), ("8", "8 *", 2), ("9", "9 (", 2), ("0", "0 )", 2), ("Minus", "- _", 2), ("Equals", "= +", 2), ("Backspace", "Backspace", 4));
        AddRow(2, ("Tab", "Tab", 3), ("Q", "Q", 2), ("W", "W", 2), ("E", "E", 2), ("R", "R", 2), ("T", "T", 2), ("Y", "Y", 2), ("U", "U", 2), ("I", "I", 2), ("O", "O", 2), ("P", "P", 2), ("LeftBracket", "[ {", 2), ("RightBracket", "] }", 2), ("Backslash", "\\ |", 3));
        AddRow(3, ("CapsLock", "Caps Lock", 4), ("A", "A", 2), ("S", "S", 2), ("D", "D", 2), ("F", "F", 2), ("G", "G", 2), ("H", "H", 2), ("J", "J", 2), ("K", "K", 2), ("L", "L", 2), ("Semicolon", "; :", 2), ("Quote", "' \"", 2), ("Enter", "Enter", 4));
        AddRow(4, ("Shift", "Shift", 5), ("Z", "Z", 2), ("X", "X", 2), ("C", "C", 2), ("V", "V", 2), ("B", "B", 2), ("N", "N", 2), ("M", "M", 2), ("Comma", ", <", 2), ("Period", ". >", 2), ("Slash", "/ ?", 2), ("Shift", "Shift", 5));
        AddRow(5, ("Ctrl", "Ctrl", 3), ("Win", "Win", 3), ("Alt", "Alt", 3), ("Space", "Space", 12), ("Alt", "Alt", 3), ("Win", "Win", 3), ("Ctrl", "Ctrl", 3));
        body.Controls.Add(keyboard, 0, 0);
        var navigation = Grid(3, 7);
        var nav = new[] { "Insert", "Home", "PageUp", "Delete", "End", "PageDown", "", "", "", "", "Up", "", "Left", "Down", "Right", "", "", "" };
        for (var i = 0; i < nav.Length; i++) if (nav[i].Length != 0) navigation.Controls.Add(Key(nav[i], nav[i] switch { "PageUp" => "PgUp", "PageDown" => "PgDn", "Insert" => "Ins", "Delete" => "Del", _ => nav[i] }), i % 3, i / 3 + 1);
        body.Controls.Add(navigation, 1, 0); layout.Controls.Add(body);

        // The compact number pad is deliberately ordered 1-3, 4-6, 7-9 beneath the main keyboard.
        var extras = new Panel { Dock = DockStyle.Fill };
        var numberPad = new GroupBox { Text = "Number pad", Dock = DockStyle.Left, Width = 180 };
        var pad = Grid(3, 3);
        for (var number = 1; number <= 9; number++)
        {
            pad.Controls.Add(Key("Numpad" + number, number.ToString()), (number - 1) % 3, (number - 1) / 3);
        }
        numberPad.Controls.Add(pad); extras.Controls.Add(numberPad);
        layout.Controls.Add(extras);
        layout.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(1080, 0), Text = "Select one regular key. Ctrl, Alt, Shift and Win toggle independently; left/right copies select the same modifier. Caps Lock is a regular key. F12 is reserved by Windows." });
        RefreshSelection();

        void AddRow(int row, params (string Token, string Label, int Width)[] keys)
        {
            var column = 0;
            foreach (var item in keys) { var key = Key(item.Token, item.Label); keyboard.Controls.Add(key, column, row + 1); keyboard.SetColumnSpan(key, item.Width); column += item.Width; }
        }
    }

    private static TableLayoutPanel Grid(int columns, int rows)
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows, Margin = new Padding(0, 4, 0, 4) };
        for (var i = 0; i < columns; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        for (var i = 0; i < rows; i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / rows));
        return grid;
    }

    private static uint ModifierFlag(string token) => token switch { "Alt" => 1, "Ctrl" => 2, "Shift" => 4, "Win" => 8, _ => 0 };
    private IEnumerable<string> ModifierNames() => new[] { "Ctrl", "Shift", "Alt", "Win" }.Where(token => (_modifiers & ModifierFlag(token)) != 0);

    private CheckBox Key(string token, string label)
    {
        var modifier = ModifierFlag(token);
        var copies = _keys.GetValueOrDefault(token);
        var key = new CheckBox { Name = modifier == 0 ? "Key_" + token : (copies == null ? "" : "Right") + token + "Modifier",
            Text = label, Tag = token, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Fill, Margin = new Padding(2), AutoEllipsis = true, UseMnemonic = false, AccessibleName = token,
            Enabled = token != "F12" };
        if (copies == null) _keys[token] = copies = [];
        copies.Add(key);
        key.CheckedChanged += (_, _) =>
        {
            if (_updating) return;
            if (modifier != 0) { if (key.Checked) _modifiers |= modifier; else _modifiers &= ~modifier; }
            else _selectedKey = key.Checked ? token : null;
            RefreshSelection(); SelectionChanged?.Invoke();
        };
        return key;
    }

    public void SelectKey(string? token)
    {
        if (token != null && (!_keys.ContainsKey(token) || ModifierFlag(token) != 0 || token == "F12")) throw new ArgumentException("Select one supported regular key.", nameof(token));
        _selectedKey = token; RefreshSelection(); SelectionChanged?.Invoke();
    }

    private void RefreshSelection()
    {
        // Suppress events while synchronizing both Shift/Ctrl/Alt/Win copies and clearing the previous regular key.
        _updating = true;
        try
        {
            foreach (var (token, copies) in _keys)
            foreach (var key in copies)
            {
                var flag = ModifierFlag(token);
                key.Checked = flag == 0 ? _selectedKey == token : (_modifiers & flag) != 0;
                key.UseVisualStyleBackColor = false;
                key.BackColor = key.Checked ? DarkOwlTheme.Selection : DarkOwlTheme.Surface;
                key.ForeColor = key.Checked ? DarkOwlTheme.Accent : DarkOwlTheme.Foreground;
            }
            _selected.Text = "Key: " + (GestureText.Length == 0 ? "(none)" : GestureText) + (_selectedKey == null ? " — no regular key" : "");
        }
        finally { _updating = false; }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _keyboardFont.Dispose();
    }
}
