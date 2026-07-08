using System.Text;

namespace SmbMounter
{
    internal static class Program
    {
        // 单实例互斥
        private static readonly Mutex _mutex = new(true, "SmbMounter_SingleInstance");
        private static NotifyIcon? _trayIcon;
        private static MainForm? _mainForm;
        private static Icon? _appIcon;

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
            // 注册 CodePages 编码提供程序，使 Encoding.Default 返回系统 ANSI 编码（中文 Windows = GBK）
            // .NET 8 默认只包含 UTF-8，不注册的话 net use 输出的中文会乱码
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            // 单实例检测
            if (!_mutex.WaitOne(0, false))
            {
                MessageBox.Show("SMB 挂载助手已在运行", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetHighDpiMode(HighDpiMode.SystemAware);

            // 加载配置
            var config = ConfigManager.Load();
            var startMinimized = args.Contains("--minimized") || config.StartMinimized;

            // 设置系统全局 persistent:no（防止 Windows 自动恢复映射导致 Explorer 卡死）
            SmbMountService.SetPersistentNo();

            // 创建托盘图标
            _trayIcon = CreateTrayIcon();

            // 创建主窗口
            var icon = LoadAppIcon();
            _mainForm = new MainForm(config, icon);
            _mainForm.SetTrayIcon(_trayIcon);

            if (!startMinimized)
                _mainForm.Show();

            // 开机自动挂载
            if (config.AutoMountOnStart && config.Drives.Any(d => d.Enabled))
            {
                _ = AutoMountAsync(config);
            }

            Application.Run();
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
                if (_mainForm == null) return;
                var config = ConfigManager.Load();
                await SmbMountService.MountAllAsync(config);
                ShowBalloon("挂载完成");
            });
            menu.Items.Add("🔓 全部卸载", null, (_, _) =>
            {
                var config = ConfigManager.Load();
                SmbMountService.UnmountAll(config.Drives);
                ShowBalloon("已全部卸载");
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("⚙️ 设置", null, (_, _) =>
            {
                ShowMainForm();
                // 触发设置按钮点击
            });
            menu.Items.Add(new ToolStripSeparator());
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

        private static void OnExit(object? sender, EventArgs e)
        {
            // 退出前卸载所有由本程序挂载的驱动器
            try
            {
                var config = ConfigManager.Load();
                SmbMountService.UnmountAll(config.Drives);
                ShowBalloon("已卸载所有驱动器并退出");
            }
            catch { }

            _trayIcon?.Dispose();
            _mutex.ReleaseMutex();
            Application.Exit();
        }

        // ─── 开机自动挂载 ──────────────────────────────

        private static async Task AutoMountAsync(AppConfig config)
        {
            if (config.MountDelaySeconds > 0)
            {
                ShowBalloon($"等待 {config.MountDelaySeconds} 秒后开始挂载...");
                await Task.Delay(config.MountDelaySeconds * 1000);
            }

            // 检测网络连通性：尝试 ping 第一个驱动器的主机
            await WaitForNetworkAsync(config);

            var progress = new Progress<string>(_ => { });
            await SmbMountService.MountAllAsync(config, progress);

            if (config.ShowNotificationOnMount)
            {
                var mounted = SmbMountService.GetMountedDrives();
                ShowBalloon($"挂载完成，已连接 {mounted.Count} 个驱动器");
            }
        }

        /// <summary>
        /// 等待网络就绪：检测第一个驱动器的主机是否可达
        /// </summary>
        private static async Task WaitForNetworkAsync(AppConfig config, int maxWaitSeconds = 60)
        {
            var firstDrive = config.Drives.FirstOrDefault(d => d.Enabled);
            if (firstDrive == null) return;

            // 从 SMB 路径提取主机名或 IP
            var host = ExtractHost(firstDrive.RemotePath);
            if (host == null) return;

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < maxWaitSeconds)
            {
                if (CanReachHost(host))
                    return;

                await Task.Delay(2000);
            }
        }

        private static string? ExtractHost(string remotePath)
        {
            // \\192.168.1.100\share -> 192.168.1.100
            if (remotePath.StartsWith(@"\\"))
            {
                var part = remotePath.Substring(2);
                var slashIdx = part.IndexOf('\\');
                return slashIdx > 0 ? part.Substring(0, slashIdx) : part;
            }
            return null;
        }

        private static bool CanReachHost(string host)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ping",
                    Arguments = $"-n 1 -w 1000 {host}",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var proc = System.Diagnostics.Process.Start(psi)!;
                proc.WaitForExit(3000);
                return proc.ExitCode == 0;
            }
            catch { return false; }
        }
    }
}
