using System.Diagnostics;

namespace WinOps;

/// <summary>Read-only preview until Proceed. A monotonic deadline cannot be extended by interaction.</summary>
public sealed class CopyPreviewDialog : Form
{
    private readonly CheckedListBox _items = new() { Name = "CopyItems", Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly Label _remaining = new() { AutoSize = true };
    private readonly Button _proceed = new() { Name = "ProceedCopy", Text = "Proceed", AutoSize = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly Stopwatch _elapsed = new();
    private readonly CopyPreview _preview;
    private readonly TimeSpan _timeout;
    public IReadOnlyList<string> SelectedPaths => _items.CheckedIndices.Cast<int>().Select(i => _preview.Items[i].RelativePath).ToArray();

    public CopyPreviewDialog(CopyPreview preview, TimeSpan? timeout = null)
    {
        _preview = preview; _timeout = timeout ?? TimeSpan.FromSeconds(30);
        Text = "Copy new files — Preview"; Width = 1000; Height = 650; MinimumSize = new Size(700, 450);
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(16) };
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.Percent, 100)); layout.RowStyles.Add(new(SizeType.AutoSize));
        var heading = new TextBox { ReadOnly = true, Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Horizontal, Dock = DockStyle.Fill, Height = 95,
            Text = $"Source: {preview.Source}\r\nDestination: {preview.Destination}\r\nCheck items to copy. Unchecking a folder excludes its contents. No changes until Proceed." };
        foreach (var item in preview.Items)
            _items.Items.Add($"{item.RelativePath}{(item.IsDirectory ? "  [new folder]" : item.Overwrite ? "  [replace smaller file]" : "  [new file]")}", true);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var cancel = new Button { Text = "Cancel", Name = "CancelCopy", DialogResult = DialogResult.Cancel, AutoSize = true };
        _proceed.Enabled = preview.Items.Count > 0;
        _proceed.Click += (_, _) => { DialogResult = _elapsed.Elapsed >= _timeout ? DialogResult.Cancel : DialogResult.OK; Close(); };
        // Also clear descendants visually; checking a child restores the missing parent directories it needs.
        var updating = false;
        _items.ItemCheck += (_, e) =>
        {
            if (updating) return;
            updating = true;
            try
            {
                var item = preview.Items[e.Index];
                for (var i = 0; i < preview.Items.Count; i++)
                {
                    if (i == e.Index) continue;
                    var other = preview.Items[i];
                    bool Under(string path, string parent) => parent == "." || path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                    if (e.NewValue == CheckState.Unchecked && item.IsDirectory && Under(other.RelativePath, item.RelativePath)) _items.SetItemChecked(i, false);
                    if (e.NewValue == CheckState.Checked && other.IsDirectory && Under(item.RelativePath, other.RelativePath)) _items.SetItemChecked(i, true);
                }
            }
            finally { updating = false; }
        };
        buttons.Controls.AddRange([cancel, _proceed, _remaining]);
        layout.Controls.Add(heading); layout.Controls.Add(_items); layout.Controls.Add(buttons); Controls.Add(layout);
        CancelButton = cancel; DarkOwlTheme.Apply(this);
        _timer.Tick += (_, _) => UpdateDeadline();
        Shown += (_, _) => { _elapsed.Start(); UpdateDeadline(); _timer.Start(); cancel.Focus(); };
    }

    private void UpdateDeadline()
    {
        _remaining.Text = $"Cancels in {Math.Max(0, (int)Math.Ceiling((_timeout - _elapsed.Elapsed).TotalSeconds))} seconds";
        if (_elapsed.Elapsed >= _timeout) { _timer.Stop(); DialogResult = DialogResult.Cancel; Close(); }
    }
    protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }
}
