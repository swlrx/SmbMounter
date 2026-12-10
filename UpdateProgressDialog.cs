namespace SmbMounter;

internal sealed class UpdateProgressDialog : Form
{
    private readonly CancellationTokenSource _cancel = new();
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Top, Height = 25 };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 28, Text = "正在连接 GitHub…" };

    internal UpdateProgressDialog(Version version)
    {
        Text = $"正在下载 SmbMounter {version}";
        ClientSize = new Size(380, 105);
        Padding = new Padding(12);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = false;
        var cancel = new Button { Text = "取消", Dock = DockStyle.Bottom, Height = 28 };
        cancel.Click += (_, _) => CancelDownload();
        Controls.AddRange([cancel, _bar, _status]);
    }

    internal CancellationToken Token => _cancel.Token;
    internal void Report(int percent)
    {
        if (IsDisposed || _cancel.IsCancellationRequested) return;
        _bar.Value = percent;
        _status.Text = $"已下载 {percent}%";
    }

    private void CancelDownload()
    {
        _status.Text = "正在取消…";
        _cancel.Cancel();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            CancelDownload();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cancel.Dispose();
        base.Dispose(disposing);
    }
}
