using System.Diagnostics;

namespace WinOps;

/// <summary>Read-only preview until Proceed. A monotonic deadline cannot be extended by interaction.</summary>
public sealed class CopyPreviewDialog : Form
{
    private readonly CheckedListBox _items = new() { Name = "CopyItems", Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly Label _totals = new() { Name = "CopyTotals", AutoSize = true, Margin = new Padding(8) };
    private readonly Label _folderStatus = new() { Name = "FolderOpenStatus", AutoSize = true, MaximumSize = new Size(900, 0) };
    private readonly Label _remaining = new() { AutoSize = true };
    private readonly Button _proceed = new() { Name = "ProceedCopy", Text = "Proceed", AutoSize = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly Stopwatch _elapsed = new();
    private readonly CopyPreview _preview;
    private readonly TimeSpan _timeout;
    public IReadOnlyList<string> SelectedPaths => _items.CheckedIndices.Cast<int>().Select(i => _preview.Items[i].RelativePath).ToArray();

    public CopyPreviewDialog(CopyPreview preview, TimeSpan? timeout = null, Action<string>? openFolder = null, Action<string>? reportWarning = null)
    {
        _preview = preview; _timeout = timeout ?? TimeSpan.FromSeconds(30);
        Text = "Copy new files — Preview"; Width = 1000; Height = 650; MinimumSize = new Size(700, 450);
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16) };
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100)); layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize));
        var heading = new TextBox { Name = "CopyHeading", ReadOnly = true, Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Horizontal, Dock = DockStyle.Fill,
            Text = $"Source: {preview.Source}\r\nDestination: {preview.Destination}\r\nCheck items to copy. Unchecking a folder excludes its contents. No changes until Proceed." };
        foreach (var item in preview.Items)
            _items.Items.Add($"{item.RelativePath}{(item.IsDirectory ? "  [new folder]" : item.Overwrite ? "  [replace smaller file]" : "  [new file]")}", true);
        // TextBox preferred height is single-line even for multiline controls. Measure each line
        // with the actual font and reserve room for borders and the horizontal scrollbar.
        void SizeHeading()
        {
            var height = TextRenderer.MeasureText("Ag", heading.Font).Height * heading.Lines.Length
                + heading.Padding.Vertical + SystemInformation.Border3DSize.Height * 2 + SystemInformation.HorizontalScrollBarHeight + 12;
            heading.MinimumSize = new Size(0, height); heading.Height = height;
        }
        heading.FontChanged += (_, _) => SizeHeading(); heading.TextChanged += (_, _) => SizeHeading();
        DpiChanged += (_, _) => SizeHeading(); SizeHeading();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var cancel = new Button { Text = "Cancel", Name = "CancelCopy", DialogResult = DialogResult.Cancel, AutoSize = true };
        _proceed.Enabled = preview.Items.Count > 0;
        _proceed.Click += (_, _) => { DialogResult = _elapsed.Elapsed >= _timeout ? DialogResult.Cancel : DialogResult.OK; Close(); };
        // Also clear descendants visually; checking a child restores the missing parent directories it needs.
        var updating = false;
        void UpdateTotals(int pendingIndex = -1, CheckState pendingState = CheckState.Unchecked)
        {
            // ItemCheck fires before the clicked checkbox changes. Use its pending value while
            // all parent/child changes made by that event are already reflected in the list.
            var selected = preview.Items.Where((_, i) => i == pendingIndex ? pendingState == CheckState.Checked : _items.GetItemChecked(i)).ToArray();
            var totals = CopySelectionTotals.From(selected);
            _totals.Text = $"{totals.FileCount:N0} {(totals.FileCount == 1 ? "file" : "files")} checked — {totals.SizeBytes:N0} bytes";
            _proceed.Enabled = selected.Length > 0;
        }
        var selection = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        void SelectAll(bool value)
        {
            updating = true; _items.BeginUpdate();
            try { for (var i = 0; i < _items.Items.Count; i++) _items.SetItemChecked(i, value); }
            finally { _items.EndUpdate(); updating = false; UpdateTotals(); }
        }
        var all = new Button { Name = "SelectAllCopy", Text = "Select All", AutoSize = true };
        var none = new Button { Name = "SelectNoneCopy", Text = "Select None", AutoSize = true };
        all.Click += (_, _) => SelectAll(true); none.Click += (_, _) => SelectAll(false);
        selection.Controls.AddRange([all, none, _totals]);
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
            finally { updating = false; UpdateTotals(e.Index, e.NewValue); }
        };
        buttons.Controls.AddRange([cancel, _proceed, _remaining]);
        // Keep folder navigation at the right edge independently of the left-hand confirmation controls.
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100)); footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var folders = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        void OpenFolder(string path)
        {
            try
            {
                if (openFolder != null) openFolder(path);
                else
                {
                    if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Folder does not exist yet: " + path);
                    var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                    start.ArgumentList.Add(path); Process.Start(start);
                }
                _folderStatus.Text = "";
            }
            catch (Exception ex) { _folderStatus.Text = "Cannot open folder: " + ex.Message; reportWarning?.Invoke(_folderStatus.Text); }
        }
        var source = new Button { Name = "OpenCopySource", Text = "Open Source", AutoSize = true };
        var destination = new Button { Name = "OpenCopyDestination", Text = "Open Destination", AutoSize = true };
        source.Click += (_, _) => OpenFolder(preview.Source); destination.Click += (_, _) => OpenFolder(preview.Destination);
        folders.Controls.AddRange([source, destination]); footer.Controls.Add(buttons, 0, 0); footer.Controls.Add(folders, 1, 0);
        layout.Controls.Add(heading); layout.Controls.Add(selection); layout.Controls.Add(_items); layout.Controls.Add(_folderStatus); layout.Controls.Add(footer); Controls.Add(layout);
        UpdateTotals();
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
