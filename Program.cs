using System.Net.Sockets;

namespace SmbMounter
{
    internal static class Program
    {
        // 单实例互斥
        private static readonly Mutex _mutex = new(false, "SmbMounter_SingleInstance");
        private static NotifyIcon? _trayIcon;
        private static MainForm? _mainForm;
        private static Icon? _appIcon;
        private static readonly CancellationTokenSource Startup = new();
        private static bool _exiting;
        private static UpdateController? _updater;
        private static ToolStripMenuItem? _updateMenuItem;

        /// <summary>加载应用图标（同目录 app.ico -> 嵌入资源 -> 默认）</summary>
        private static Icon LoadAppIcon()
        {
            if (_appIcon != null) return _appIcon;
            try
            {
                // 优先从 exe 实际所在目录加载（兼容单文件发布）
                var exePath = Environment.ProcessPath;
                if (exePath != null)
                {
                    var exeDir = Path.GetDirectoryName(exePath) ?? "";
                    var icoPath = Path.Combine(exeDir, "app.ico");
                    if (File.Exists(icoPath))
                    {
                        _appIcon = new Icon(icoPath);
                        return _appIcon;
                    }
                }
                // 回退：从程序集目录
                var asmDir = AppContext.BaseDirectory;
                var asmIco = Path.Combine(asmDir, "app.ico");
                if (File.Exists(asmIco))
                {
                    _appIcon = new Icon(asmIco);
                    return _appIcon;
                }
                // 回退：从嵌入资源提取
                using var stream = typeof(Program).Assembly.GetManifestResourceStream("SmbMounter.app.ico");
                if (stream != null)
                {
                    _appIcon = new Icon(stream);
                    return _appIcon;
                }
            }
            catch { }
            _appIcon = SystemIcons.Application;
            return _appIcon;
        }

        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                if (!_mutex.WaitOne(0, false))
                {
                    MessageBox.Show("SMB 挂载助手已在运行", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            catch (AbandonedMutexException) { /* 已取得上次异常退出释放的锁 */ }

            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 加载配置
            var config = ConfigManager.Load();
            var startMinimized = args.Contains("--minimized") || config.StartMinimized;

            // 创建托盘图标
            _trayIcon = CreateTrayIcon();

            // 创建主窗口
            var icon = LoadAppIcon();
            _mainForm = new MainForm(config, icon);
            _mainForm.SetTrayIcon(_trayIcon);
            _updater = new UpdateController(_mainForm, () => ExitAsync(installNow: true));

            if (!startMinimized)
                _mainForm.Show();

            // 隐藏启动也创建句柄；在消息循环启动后才刷新和自动挂载。
            _ = _mainForm.Handle;
            _mainForm.BeginInvoke(async () =>
            {
                _ = CheckForUpdatesOnStartupAsync();
                await _mainForm.RunOperationAsync(_ => Task.FromResult("状态已刷新"));
                try { await AutoMountAsync(config); }
                catch (OperationCanceledException) when (Startup.IsCancellationRequested) { }
            });

            try { Application.Run(); }
            finally { _mutex.ReleaseMutex(); }
        }

        // ─── 系统托盘 ──────────────────────────────

        private static NotifyIcon CreateTrayIcon()
        {
            var appIcon = LoadAppIcon();
            var icon = new NotifyIcon
            {
                Icon = appIcon,
                Text = "SMB 挂载助手",
                Visible = true,
                ContextMenuStrip = CreateTrayMenu(),
            };
            icon.DoubleClick += (_, _) => ShowMainForm();
            return icon;
        }

        private static ContextMenuStrip CreateTrayMenu()
        {
            var menu = new ContextMenuStrip();

            menu.Items.Add("📂 打开主窗口", null, (_, _) => ShowMainForm());
            menu.Items.Add("🔗 全部挂载", null, async (_, _) =>
            {
                Startup.Cancel();
                if (_mainForm != null) ShowBalloon(await _mainForm.MountAllAsync() ?? "正在执行其他操作");
            });
            menu.Items.Add("🔓 全部卸载", null, async (_, _) =>
            {
                Startup.Cancel();
                if (_mainForm != null) ShowBalloon(await _mainForm.UnmountAllAsync() ?? "正在执行其他操作");
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("⚙️ 设置", null, (_, _) =>
            {
                ShowMainForm();
                _mainForm?.OpenSettings();
            });
            menu.Items.Add(new ToolStripSeparator());
            _updateMenuItem = new ToolStripMenuItem("检查更新…", null, async (_, _) => await CheckForUpdatesManuallyAsync());
            menu.Items.Add(_updateMenuItem);
            menu.Opening += (_, _) =>
            {
                if (_updater == null) return;
                _updateMenuItem.Text = _updater.MenuText;
                _updateMenuItem.Enabled = !_updater.IsBusy && !_exiting;
            };
            menu.Items.Add("❌ 退出", null, OnExit);

            return menu;
        }

        private static void ShowMainForm()
        {
            if (_mainForm == null) return;
            _mainForm.Show();
            _mainForm.WindowState = FormWindowState.Normal;
            _mainForm.Activate();
        }

        private static void ShowBalloon(string text)
        {
            if (_trayIcon != null)
            {
                _trayIcon.BalloonTipTitle = "SMB 挂载助手";
                _trayIcon.BalloonTipText = text;
                _trayIcon.ShowBalloonTip(3000);
            }
        }

        internal static void CancelStartupMount() => Startup.Cancel();

        internal static async Task CheckForUpdatesManuallyAsync()
        {
            if (_updater == null || _exiting) return;
            if (_updater.IsBusy)
            {
                ShowBalloon("正在检查或下载更新，请稍候");
                return;
            }
            await _updater.CheckAsync(interactive: true);
        }

        private static async Task CheckForUpdatesOnStartupAsync()
        {
            await Task.Delay(3000);
            if (_updater != null && !_exiting) await _updater.CheckAsync(interactive: false);
        }

        private static async void OnExit(object? sender, EventArgs e) => await ExitAsync(installNow: false);

        private static async Task ExitAsync(bool installNow)
        {
            if (_mainForm == null || _exiting) return;
            if (_updater?.IsBusy == true)
            {
                ShowBalloon("正在检查或下载更新，请稍后退出");
                return;
            }
            _exiting = true;
            Startup.Cancel();
            var result = await _mainForm.RunOperationAsync(p => Task.FromResult(SmbMountService.UnmountOwned(p)), refresh: false);
            if (result == null)
            {
                _exiting = false;
                ShowBalloon("正在执行挂载或刷新，请稍后再退出");
                return;
            }
            if (result != "卸载操作完成" && MessageBox.Show($"{result}。仍要退出吗？", "退出",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                _exiting = false;
                return;
            }
            if (_updater?.TryLaunchInstaller(restart: installNow) == false &&
                (installNow || MessageBox.Show("是否先退出，不安装更新？", "退出", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes))
            {
                _exiting = false;
                return;
            }
            _trayIcon?.Dispose();
            Application.Exit();
        }

        private static async Task AutoMountAsync(AppConfig config)
        {
            if (!config.AutoMountOnStart || !config.Drives.Any(d => d.Enabled)) return;
            if (config.MountDelaySeconds > 0)
            {
                ShowBalloon($"等待 {config.MountDelaySeconds} 秒后开始挂载...");
                await Task.Delay(TimeSpan.FromSeconds(config.MountDelaySeconds), Startup.Token);
            }
            var firstDrive = config.Drives.FirstOrDefault(d => d.Enabled);
            var host = firstDrive == null ? null : ExtractHost(firstDrive.RemotePath);
            if (host != null) await WaitForNetworkAsync(host, Startup.Token);
            Startup.Token.ThrowIfCancellationRequested();
            if (!config.AutoMountOnStart || _mainForm == null) return;
            while (config.AutoMountOnStart && config.Drives.Any(d => d.Enabled))
            {
                Startup.Token.ThrowIfCancellationRequested();
                var result = await _mainForm.MountAllAsync();
                if (result != null)
                {
                    if (config.ShowNotificationOnMount) ShowBalloon(result);
                    break;
                }
                await Task.Delay(500, Startup.Token);
            }
        }

        private static async Task WaitForNetworkAsync(string host, CancellationToken ct)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 60)
            {
                using var client = new TcpClient();
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attempt.CancelAfter(TimeSpan.FromSeconds(2));
                try { await client.ConnectAsync(host, 445, attempt.Token); return; }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                catch (SocketException) { }
                await Task.Delay(2000, ct);
            }
        }

        private static string? ExtractHost(string remotePath)
        {
            // \\192.168.1.100\share -> 192.168.1.100
            if (SmbMountService.IsSharePath(remotePath))
            {
                var part = remotePath.Substring(2);
                var slashIdx = part.IndexOf('\\');
                return slashIdx > 0 ? part.Substring(0, slashIdx) : part;
            }
            return null;
        }
    }
}