namespace WinOps;

/// <summary>Editable path entry with ten recent values. History deletion is never filesystem deletion.</summary>
public sealed class PathHistoryComboBox : ComboBox
{
    private readonly DialogPreferences _preferences;
    private readonly Func<bool> _isFolder;
    private readonly Action<Exception>? _reportError;

    public PathHistoryComboBox(DialogPreferences preferences, Func<bool> isFolder, Action<Exception>? reportError = null)
    {
        _preferences = preferences; _isFolder = isFolder; _reportError = reportError;
        DropDownStyle = ComboBoxStyle.DropDown; MaxDropDownItems = 10; IntegralHeight = false;
        AutoCompleteMode = AutoCompleteMode.SuggestAppend; AutoCompleteSource = AutoCompleteSource.ListItems;
        AccessibleDescription = "Recent paths. Ctrl+Delete removes the selected history entry without deleting its file or folder.";
    }

    public void ReloadHistory()
    {
        var text = Text;
        BeginUpdate();
        try { Items.Clear(); Items.AddRange(_preferences.RecentPaths(_isFolder()).Cast<object>().ToArray()); Text = text; }
        finally { EndUpdate(); }
    }

    public bool RemoveSelectedHistoryEntry()
    {
        var value = SelectedItem as string ?? Items.Cast<string>().FirstOrDefault(item => item.Equals(Text, StringComparison.OrdinalIgnoreCase));
        if (value == null) return false;
        try
        {
            var index = Items.IndexOf(value);
            _preferences.ForgetPath(value, _isFolder()); ReloadHistory();
            if (Items.Count > 0) SelectedIndex = Math.Min(Math.Max(0, index), Items.Count - 1);
            else { SelectedIndex = -1; Text = ""; }
        }
        catch (Exception ex) { _reportError?.Invoke(ex); }
        return true;
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Delete) && RemoveSelectedHistoryEntry()) return true;
        return base.ProcessCmdKey(ref message, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == (Keys.Control | Keys.Delete) && RemoveSelectedHistoryEntry()) { e.Handled = true; e.SuppressKeyPress = true; return; }
        base.OnKeyDown(e);
    }
}
