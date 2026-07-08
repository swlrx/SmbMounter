namespace SmbMounter
{
    /// <summary>
    /// 主窗口 — 驱动器列表管理 + 挂载/卸载操作
    /// </summary>
    public class MainForm : Form
    {
        private AppConfig _config;
        private NotifyIcon? _trayIcon;

        // 控件
        private DataGridView _grid = null!;
        private Button _btnAdd = null!;
        private Button _btnMountAll = null!;
        private Button _btnUnmountAll = null!;
        private Button _btnSettings = null!;
        private Button _btnRefresh = null!;
        private StatusStrip _statusBar = null!;
        private ToolStripStatusLabel _statusLabel = null!;
        private TextBox _logBox = null!;

        public MainForm(AppConfig config, Icon? appIcon = null)
        {
            _config = config;
            InitializeComponent();
            if (appIcon != null)
                Icon = appIcon;
            LoadDrives();
            _ = RefreshStatusAsync();
        }

        public void SetTrayIcon(NotifyIcon trayIcon) => _trayIcon = trayIcon;

        private void InitializeComponent()
        {
            // ── 窗体属性 ──
            var ver = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
            Text = $"SMB 挂载助手 v{ver}";
            Size = new Size(720, 520);
            MinimumSize = new Size(600, 400);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = SystemIcons.Application;
            FormClosing += OnFormClosing;

            // ── 顶部按钮栏 ──
            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(6),
                FlowDirection = FlowDirection.LeftToRight,
            };

            _btnAdd = MakeButton("➕ 添加", OnAddDrive);
            _btnMountAll = MakeButton("🔗 全部挂载", OnMountAll);
            _btnUnmountAll = MakeButton("🔓 全部卸载", OnUnmountAll);
            _btnRefresh = MakeButton("🔄 刷新状态", async (_, _) => await RefreshStatusAsync());
            _btnSettings = MakeButton("⚙️ 设置", OnSettings);
            toolbar.Controls.AddRange(new Control[] { _btnAdd, _btnMountAll, _btnUnmountAll, _btnRefresh, _btnSettings });

            // ── 驱动器列表 ──
            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(230, 230, 230),
                RowHeadersVisible = false,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(245, 245, 245),
                    Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Font = new Font("Microsoft YaHei UI", 9F),
                    SelectionBackColor = Color.FromArgb(51, 153, 255),
                    SelectionForeColor = Color.White,
                },
            };

            _grid.Columns.AddRange(
                new DataGridViewCheckBoxColumn
                {
                    Name = "Enabled", HeaderText = "启用", Width = 50,
                    DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter },
                },
                new DataGridViewTextBoxColumn { Name = "DriveLetter", HeaderText = "盘符", Width = 55 },
                new DataGridViewTextBoxColumn { Name = "RemotePath", HeaderText = "SMB 路径", Width = 220 },
                new DataGridViewTextBoxColumn { Name = "Username", HeaderText = "用户名", Width = 90 },
                new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "状态", Width = 70 },
                new DataGridViewTextBoxColumn { Name = "Remark", HeaderText = "备注", FillWeight = 100 }
            );
            ((DataGridViewColumn)_grid.Columns["RemotePath"]!).AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            ((DataGridViewColumn)_grid.Columns["Remark"]!).AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            _grid.CellDoubleClick += OnGridDoubleClick;
            _grid.CellContentClick += OnGridCellContentClick;
            _grid.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Delete) OnDeleteDrive();
                if (e.KeyCode == Keys.Enter) OnEditDrive();
            };

            // ── 底部日志区 ──
            _logBox = new TextBox
            {
                Dock = DockStyle.Bottom,
                Height = 80,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.5F),
                BackColor = Color.FromArgb(30, 30, 30),
                ForeColor = Color.FromArgb(200, 255, 200),
            };

            // ── 状态栏 ──
            _statusBar = new StatusStrip { BackColor = Color.FromArgb(245, 245, 245) };
            _statusLabel = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _statusBar.Items.Add(_statusLabel);

            // ── 右键菜单 ──
            var ctxMenu = new ContextMenuStrip();
            ctxMenu.Items.Add("✏️ 编辑", null, (_, _) => OnEditDrive());
            ctxMenu.Items.Add("🗑️ 删除", null, (_, _) => OnDeleteDrive());
            ctxMenu.Items.Add(new ToolStripSeparator());
            ctxMenu.Items.Add("🔗 挂载此项", null, OnMountSelected);
            ctxMenu.Items.Add("🔓 卸载此项", null, OnUnmountSelected);
            ctxMenu.Items.Add(new ToolStripSeparator());
            ctxMenu.Items.Add("☑️ 切换启用/禁用", null, OnToggleSelected);
            _grid.ContextMenuStrip = ctxMenu;

            // ── 布局 ──
            var mainPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0) };
            mainPanel.Controls.Add(_grid);
            mainPanel.Controls.Add(_logBox);

            Controls.Add(mainPanel);
            Controls.Add(toolbar);
            Controls.Add(_statusBar);

            // ── 拖拽窗口 ──
            toolbar.MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    // 允许拖拽
                }
            };
        }

        // ─── 数据加载 ──────────────────────────────

        private void LoadDrives()
        {
            _grid.Rows.Clear();
            foreach (var d in _config.Drives)
            {
                var mounted = SmbMountService.IsMounted(d.DriveLetter);
                var statusText = mounted ? "✅ 已挂载" : "⬜ 未挂载";
                var idx = _grid.Rows.Add(d.Enabled, $"{d.DriveLetter}:", d.RemotePath,
                    d.Username ?? "-", statusText, d.Remark ?? "");
                _grid.Rows[idx].Tag = d;
            }
        }

        private async Task RefreshStatusAsync()
        {
            _statusLabel.Text = "正在刷新状态...";
            _btnRefresh.Enabled = false;
            try
            {
                await Task.Run(() =>
                {
                    for (int i = 0; i < _grid.Rows.Count; i++)
                    {
                        var drive = _grid.Rows[i].Tag as SmbDrive;
                        if (drive == null) continue;
                        var mounted = SmbMountService.IsMounted(drive.DriveLetter);
                        var rowIdx = i; // capture for closure
                        var isMounted = mounted;
                        this.BeginInvoke(() =>
                        {
                            _grid.Rows[rowIdx].Cells["Status"].Value = isMounted ? "✅ 已挂载" : "⬜ 未挂载";
                        });
                    }
                });
                _statusLabel.Text = $"共 {_config.Drives.Count} 个配置，就绪";
            }
            finally
            {
                _btnRefresh.Enabled = true;
            }
        }

        // ─── 操作方法 ──────────────────────────────

        private async void OnMountAll(object? sender, EventArgs e)
        {
            SetBusy(true);
            var progress = new Progress<string>(msg =>
            {
                Log(msg);
                _statusLabel.Text = msg;
            });

            try
            {
                await SmbMountService.MountAllAsync(_config, progress);
                await RefreshStatusAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void OnUnmountAll(object? sender, EventArgs e)
        {
            var progress = new Progress<string>(msg =>
            {
                Log(msg);
                _statusLabel.Text = msg;
            });
            SmbMountService.UnmountAll(_config.Drives, progress);
            _ = RefreshStatusAsync();
        }

        private void OnAddDrive(object? sender, EventArgs e)
        {
            using var dlg = new DriveEditDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _config.Drives.Add(dlg.Drive);
                ConfigManager.Save(_config);
                LoadDrives();
            }
        }

        private void OnEditDrive()
        {
            if (_grid.SelectedRows.Count == 0) return;
            var row = _grid.SelectedRows[0];
            var drive = row.Tag as SmbDrive;
            if (drive == null) return;

            using var dlg = new DriveEditDialog(drive);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                ConfigManager.Save(_config);
                LoadDrives();
            }
        }

        private void OnDeleteDrive()
        {
            if (_grid.SelectedRows.Count == 0) return;
            var row = _grid.SelectedRows[0];
            var drive = row.Tag as SmbDrive;
            if (drive == null) return;

            if (MessageBox.Show($"确定删除 {drive.DriveLetter}: ({drive.RemotePath}) ?",
                "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _config.Drives.Remove(drive);
                ConfigManager.Save(_config);
                LoadDrives();
            }
        }

        private async void OnMountSelected(object? sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0) return;
            var drive = _grid.SelectedRows[0].Tag as SmbDrive;
            if (drive == null) return;

            SetBusy(true);
            var progress = new Progress<string>(msg => { Log(msg); _statusLabel.Text = msg; });
            await SmbMountService.MountWithRetryAsync(drive, _config.RetryCount,
                _config.RetryIntervalSeconds, progress);
            SetBusy(false);
            await RefreshStatusAsync();
        }

        private void OnUnmountSelected(object? sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0) return;
            var drive = _grid.SelectedRows[0].Tag as SmbDrive;
            if (drive == null) return;

            var (ok, msg) = SmbMountService.Unmount(drive.DriveLetter);
            Log(ok ? $"✓ {drive.DriveLetter}: 已卸载" : $"✗ {msg}");
            _ = RefreshStatusAsync();
        }

        private void OnToggleSelected(object? sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0) return;
            var drive = _grid.SelectedRows[0].Tag as SmbDrive;
            if (drive == null) return;

            drive.Enabled = !drive.Enabled;
            ConfigManager.Save(_config);
            LoadDrives();
        }

        private void OnGridDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0) OnEditDrive();
        }

        private void OnGridCellContentClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Enabled") return;

            var drive = _grid.Rows[e.RowIndex].Tag as SmbDrive;
            if (drive == null) return;

            // grid 只读模式下勾选框不会自动切换，手动取反并写回 cell
            var current = (bool)_grid.Rows[e.RowIndex].Cells["Enabled"].Value!;
            drive.Enabled = !current;
            _grid.Rows[e.RowIndex].Cells["Enabled"].Value = drive.Enabled;
            ConfigManager.Save(_config);
        }

        private void OnSettings(object? sender, EventArgs e)
        {
            using var dlg = new SettingsDialog(_config);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _config = dlg.Config;
                ConfigManager.Save(_config);
            }
        }

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && _trayIcon != null)
            {
                e.Cancel = true;
                Hide();
            }
        }

        // ─── 工具方法 ──────────────────────────────

        private void SetBusy(bool busy)
        {
            _btnMountAll.Enabled = !busy;
            _btnUnmountAll.Enabled = !busy;
            _btnAdd.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            _statusLabel.Text = busy ? "正在操作..." : $"共 {_config.Drives.Count} 个配置，就绪";
        }

        private void Log(string message)
        {
            var time = DateTime.Now.ToString("HH:mm:ss");
            _logBox.AppendText($"[{time}] {message}{Environment.NewLine}");
        }

        private static Button MakeButton(string text, EventHandler handler)
        {
            var btn = new Button
            {
                Text = text,
                Size = new Size(100, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(245, 245, 245),
                Font = new Font("Microsoft YaHei UI", 9F),
                Cursor = Cursors.Hand,
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(230, 240, 255);
            btn.Click += handler;
            return btn;
        }
    }
}
