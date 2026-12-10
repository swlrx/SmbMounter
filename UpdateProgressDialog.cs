using System.Runtime.InteropServices;

namespace SmbMounter;

internal sealed class UpdateProgressDialog : Form
{
    private static readonly Color Background = Color.FromArgb(32, 32, 32);
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Fill, Maximum = 1000 };
    private readonly Label _percent = Detail(ContentAlignment.MiddleLeft);
    private readonly Label _size = Detail(ContentAlignment.MiddleCenter);
    private readonly Label _speed = Detail(ContentAlignment.MiddleRight);
    private readonly Form _main;
    private readonly TaskbarProgress _taskbar = new();

    internal UpdateProgressDialog(Form main, Version version, long total)
    {
        _main = main;
        Text = "正在下载更新";
        Font = new Font("Microsoft YaHei UI", 9);
        ClientSize = new Size(560, 215);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Background;
        ForeColor = Color.WhiteSmoke;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        ShowInTaskbar = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(25, 17, 25, 12), ColumnCount = 3, RowCount = 5 };
        for (var i = 0; i < 3; i++) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        foreach (var height in new[] { 36, 35, 23, 36, 45 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        void Full(Control c, int row) { layout.Controls.Add(c, 0, row); layout.SetColumnSpan(c, 3); }
        Full(new Label { Text = "正在下载 SmbMounter 更新", Dock = DockStyle.Fill, ForeColor = ForeColor,
            Font = new Font(Font.FontFamily, 13, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft }, 0);
        Full(new Label { Text = $"版本 {version}", Dock = DockStyle.Fill, ForeColor = Color.Silver,
            TextAlign = ContentAlignment.MiddleLeft }, 1);
        Full(_bar, 2);
        layout.Controls.Add(_percent, 0, 3);
        layout.Controls.Add(_size, 1, 3);
        layout.Controls.Add(_speed, 2, 3);
        var hide = new Button { Text = "隐藏", Anchor = AnchorStyles.Right, Width = 96, Height = 32,
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(68, 68, 68), ForeColor = ForeColor };
        hide.FlatAppearance.BorderSize = 0;
        hide.Click += (_, _) => Hide();
        layout.Controls.Add(hide, 2, 4);
        Controls.Add(layout);
        _main.VisibleChanged += MainVisibilityChanged;
        _main.HandleCreated += MainVisibilityChanged;
        Report(new(0, total, 0));
    }

    private static Label Detail(ContentAlignment alignment) => new() { Dock = DockStyle.Fill, ForeColor = Color.Silver, TextAlign = alignment };

    internal void Reveal()
    {
        if (!Visible) Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    internal void Report(UpdateProgress value)
    {
        if (IsDisposed || Disposing) return;
        _bar.Value = (int)Math.Round(value.Percent * 10);
        _percent.Text = $"{value.Percent:F1}%";
        _size.Text = $"{FormatBytes(value.Transferred)} / {FormatBytes(value.Total)}";
        _speed.Text = $"{FormatBytes(value.BytesPerSecond)}/s";
        MainVisibilityChanged(null, EventArgs.Empty);
    }

    private static string FormatBytes(double size)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
        return $"{size.ToString(unit == 0 || size >= 100 ? "F0" : size >= 10 ? "F1" : "F2")} {units[unit]}";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void MainVisibilityChanged(object? sender, EventArgs e)
    {
        if (_main.IsHandleCreated && !_main.IsDisposed)
            _taskbar.Set(_main.Handle, _main.Visible ? _bar.Value : null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _main.VisibleChanged -= MainVisibilityChanged;
            _main.HandleCreated -= MainVisibilityChanged;
            if (_main.IsHandleCreated && !_main.IsDisposed) _taskbar.Set(_main.Handle, null);
            _taskbar.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class TaskbarProgress : IDisposable
    {
        private ITaskbarList3? _taskbar;
        private bool _disabled;

        internal void Set(IntPtr window, int? value)
        {
            if (_disabled) return;
            try
            {
                if (_taskbar == null)
                {
                    if (value == null) return;
                    var type = Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), throwOnError: true)!;
                    _taskbar = (ITaskbarList3)Activator.CreateInstance(type)!;
                    _taskbar.HrInit();
                }
                _taskbar.SetProgressState(window, value == null ? 0u : 2u);
                if (value.HasValue) _taskbar.SetProgressValue(window, (ulong)value.Value, 1000);
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { _disabled = true; }
        }

        public void Dispose()
        {
            if (_taskbar != null) Marshal.ReleaseComObject(_taskbar);
            _taskbar = null;
            _disabled = true;
        }
    }

    [ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        void HrInit();
        void AddTab(IntPtr window);
        void DeleteTab(IntPtr window);
        void ActivateTab(IntPtr window);
        void SetActiveAlt(IntPtr window);
        void MarkFullscreenWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
        void SetProgressValue(IntPtr window, ulong completed, ulong total);
        void SetProgressState(IntPtr window, uint flags);
    }
}
