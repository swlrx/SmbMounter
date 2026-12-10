using System.Diagnostics;
using System.Security.Cryptography;

namespace SmbMounter;

internal sealed class UpdateController
{
    private readonly Form _owner;
    private readonly Func<Task> _install;
    private bool _busy;
    private UpdateProgressDialog? _progress;
    private (UpdatePackage Package, string Path)? _ready;

    internal UpdateController(Form owner, Func<Task> install)
    {
        _owner = owner;
        _install = install;
    }

    internal bool IsBusy => _busy;
    internal bool IsReady => _ready != null;
    internal bool CanShowProgress => _progress is { IsDisposed: false };
    internal string MenuText => CanShowProgress ? "显示更新下载进度" : IsReady ? "安装已下载的更新" : _busy ? "正在检查更新…" : "检查更新…";

    internal async Task CheckAsync(bool interactive)
    {
        if (_owner.IsDisposed) return;
        if (_busy)
        {
            if (interactive && CanShowProgress) _progress!.Reveal();
            return;
        }
        if (IsReady)
        {
            if (interactive) await _install();
            return;
        }
        _busy = true;
        string? directory = null;
        bool downloading = false, installNow = false;
        try
        {
            if (!Directory.EnumerateFiles(AppContext.BaseDirectory, "unins*.dat").Any())
            {
                if (interactive) Notify("绿色版不自动覆盖文件。请到 GitHub 发布页面手动下载新版。", "检查更新");
                return;
            }
            var current = typeof(Program).Assembly.GetName().Version!;
            var package = await UpdateFeed.CheckAsync(current);
            if (package == null)
            {
                if (interactive) Notify("当前已是最新版本。", "检查更新");
                return;
            }
            if (!Confirm($"当前版本：{current.ToString(3)}\n最新版本：{package.Version}\n\n是否立即下载更新？", "发现新版本", "下载更新"))
                return;

            downloading = true;
            directory = Directory.CreateTempSubdirectory("SmbMounter-update-").FullName;
            var path = Path.Combine(directory, $"SmbMounter_Setup_{package.Version}.exe");
            using (var progress = new UpdateProgressDialog(_owner, package.Version, package.Size))
            {
                _progress = progress;
                try
                {
                    progress.Reveal();
                    await UpdateFeed.DownloadAsync(package, path, new Progress<UpdateProgress>(progress.Report), CancellationToken.None);
                }
                finally { _progress = null; }
            }
            _ready = (package, path);
            directory = null;
            installNow = Confirm($"版本 {package.Version} 已下载并校验。\n\n是否立即退出并安装？选择「稍后」可在主动退出时安装。", "更新已下载", "立即安装");
        }
        catch (OperationCanceledException)
        {
            if (interactive || downloading) Notify("下载或检查已取消，或网络请求超时。", "更新未完成");
        }
        catch (Exception ex)
        {
            if (interactive || downloading) Notify(ex.Message, downloading ? "下载更新失败" : "检查更新失败", MessageBoxIcon.Warning);
        }
        finally
        {
            if (directory != null) TryDelete(directory);
            _busy = false;
        }
        if (installNow) await _install();
    }

    internal bool TryLaunchInstaller(bool restart)
    {
        if (_ready is not { } ready) return true;
        try
        {
            // 在启动前重新验证，并在交给 Windows Shell 前禁止修改或替换该文件。
            using var file = File.Open(ready.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length != ready.Package.Size || !UpdateFeed.MatchesSha256(SHA256.HashData(file), ready.Package))
                throw new InvalidDataException("安装包已改变，未执行。请重新检查更新。");
            var start = new ProcessStartInfo(ready.Path) { UseShellExecute = true };
            start.ArgumentList.Add("/SILENT");
            start.ArgumentList.Add("/NORESTART");
            start.ArgumentList.Add(restart ? "/SMBUPDATE=RESTART" : "/SMBUPDATE=INSTALL");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("未能启动安装程序。");
            return true;
        }
        catch (Exception ex)
        {
            if (ex is IOException or InvalidDataException)
            {
                _ready = null;
                TryDelete(Path.GetDirectoryName(ready.Path)!);
            }
            Notify(ex.Message, "未能安装更新", MessageBoxIcon.Warning);
            return false;
        }
    }

    private IWin32Window? Owner => _owner.Visible && !_owner.IsDisposed ? _owner : null;
    private bool Confirm(string message, string title, string action)
    {
        using var dialog = new Form { Text = title, ClientSize = new Size(430, 158),
            AutoScaleMode = AutoScaleMode.Dpi, FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = Owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46,
            FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 2, 8, 0) };
        var later = new Button { Text = "稍后", DialogResult = DialogResult.Cancel, Width = 96 };
        var accept = new Button { Text = action, DialogResult = DialogResult.OK, Width = 96 };
        buttons.Controls.AddRange([later, accept]);
        dialog.Controls.Add(new Label { Text = message, Dock = DockStyle.Fill, Padding = new Padding(14) });
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = accept;
        dialog.CancelButton = later;
        return dialog.ShowDialog(Owner) == DialogResult.OK;
    }
    private void Notify(string message, string title, MessageBoxIcon icon = MessageBoxIcon.Information) =>
        MessageBox.Show(Owner, message, title, MessageBoxButtons.OK, icon);
    private static void TryDelete(string directory)
    {
        try { Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
