namespace SmbMounter
{
    /// <summary>
    /// 主窗口 — 驱动器列表管理 + 挂载/卸载操作
    /// </summary>
    public class MainForm : Form
    {
        private readonly AppConfig _config;
        private bool _busy;
        private bool _dialogOpen;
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
            Activated += async (_, _) => await RunOperationAsync(_ => Task.FromResult(""));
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
                AutoSize = true,
                Padding = new Padding(6),
                FlowDirection = FlowDirection.LeftToRight,
            };

            _btnAdd = MakeButton("➕ 添加", OnAddDrive);
            _btnMountAll = MakeButton("🔗 全部挂载", OnMountAll);
            _btnUnmountAll = MakeButton("🔓 全部卸载", OnUnmountAll);
            _btnRefresh = MakeButton("🔄 刷新状态", async (_, _) => await RunOperationAsync(_ => Task.FromResult("状态已刷新")));
            _btnSettings = MakeButton("⚙️ 设置", OnSettings);
            var btnUpdate = MakeButton("检查更新", async (_, _) => await Program.CheckForUpdatesManuallyAsync());
            toolbar.Controls.AddRange(new Control[] { _btnAdd, _btnMountAll, _btnUnmountAll, _btnRefresh, _btnSettings, btnUpdate });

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
                new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "状态", Width = 105 },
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
            ctxMenu.Items.Add("📋 复制配置", null, async (_, _) =>
            {
                if (_grid.SelectedRows.Count == 1 && _grid.SelectedRows[0].Tag is SmbDrive source)
                    await AddDriveAsync(source);
            });
            ctxMenu.Items.Add("🗑️ 删除", null, (_, _) => OnDeleteDrive());
            ctxMenu.Items.Add(new ToolStripSeparator());
            ctxMenu.Items.Add("🔗 挂载此项", null, OnMountSelected);
            ctxMenu.Items.Add("🔓 卸载此项", null, OnUnmountSelected);
            ctxMenu.Items.Add(new ToolStripSeparator());
            ctxMenu.Items.Add("☑️ 切换启用/禁用", null, OnToggleSelected);
            // 只为实际右击的单元格打开菜单，不沿用先前选中的行。
            _grid.CellMouseUp += (_, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.ColumnIndex < 0) return;
                _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
                _grid.Rows[e.RowIndex].Selected = true;
                ctxMenu.Show(Cursor.Position);
            };
            _grid.KeyDown += (_, e) =>
            {
                if ((e.KeyCode == Keys.Apps || (e.Shift && e.KeyCode == Keys.F10)) && _grid.CurrentCell is { } cell)
                {
                    var bounds = _grid.GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, true);
                    ctxMenu.Show(_grid, new Point(bounds.Left, bounds.Bottom));
                    e.SuppressKeyPress = true;
                }
            };

            // ── 布局 ──
            var mainPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0) };
            mainPanel.Controls.Add(_grid);
            mainPanel.Controls.Add(_logBox);

            Controls.Add(mainPanel);
            Controls.Add(toolbar);
            Controls.Add(_statusBar);

        }

        // ─── 数据加载 ──────────────────────────────

        private void LoadDrives()
        {
            _grid.Rows.Clear();
            foreach (var d in _config.Drives)
            {
                const string statusText = "待刷新";
                var idx = _grid.Rows.Add(d.Enabled, $"{d.DriveLetter}:", d.RemotePath,
                    d.Username ?? "-", statusText, d.Remark ?? "");
                _grid.Rows[idx].Tag = d;
            }
        }

        private async Task RefreshStatusAsync()
        {
            var rows = _grid.Rows.Cast<DataGridViewRow>().ToArray();
            var drives = rows.Select(row => (SmbDrive)row.Tag!).ToArray();
            var statuses = await Task.Run(() => drives.Select(SmbMountService.GetStatus).ToArray());
            if (IsDisposed) return;
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].Cells["Status"].Value = statuses[i];
                rows[i].Cells["Status"].ToolTipText = statuses[i];
            }
        }

        internal bool OperationInProgress => _busy || _dialogOpen;

        internal async Task<string?> RunOperationAsync(Func<IProgress<string>, Task<string>> operation,
            bool refresh = true, Action? onCompleted = null)
        {
            if (OperationInProgress || IsDisposed) return null;
            SetBusy(true);
            var progress = new Progress<string>(Log);
            try
            {
                var result = await Task.Run(() => operation(progress));
                if (IsDisposed) return null;
                if (result.Length > 0) Log(result);
                onCompleted?.Invoke();
                if (refresh) await RefreshStatusAsync();
                return result;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                var result = $"操作失败：{ex.Message}";
                Log(result);
                return result;
            }
            finally
            {
                if (!IsDisposed) SetBusy(false);
            }
        }

        internal Task<string?> MountAllAsync(CancellationToken ct = default) => RunOperationAsync(p => SmbMountService.MountAllAsync(_config, p, ct));
        internal Task<string?> UnmountAllAsync() => RunOperationAsync(p => Task.FromResult(SmbMountService.UnmountAll(_config.Drives, p)));
        private async void OnMountAll(object? sender, EventArgs e)
        {
            Program.CancelStartupMount();
            await MountAllAsync();
        }
        private async void OnUnmountAll(object? sender, EventArgs e)
        {
            Program.CancelStartupMount();
            await UnmountAllAsync();
        }

        private async void OnAddDrive(object? sender, EventArgs e) => await AddDriveAsync();

        private async Task AddDriveAsync(SmbDrive? template = null)
        {
            if (OperationInProgress || IsDisposed) return;
            using var dlg = new DriveEditDialog(_config.Drives, existing: null, template: template);
            if (ShowOwnedDialog(dlg) == DialogResult.OK)
            {
                _config.Drives.Add(dlg.Drive);
                try { ConfigManager.Save(_config); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _config.Drives.Remove(dlg.Drive);
                    MessageBox.Show(this, $"配置未保存：{ex.Message}", "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                LoadDrives();
                if (dlg.MountAfterSave) await MountDriveAsync(dlg.Drive);
                else await RunOperationAsync(_ => Task.FromResult("状态已刷新"));
            }
        }

        private async void OnEditDrive()
        {
            if (_grid.SelectedRows.Count == 0) return;
            var row = _grid.SelectedRows[0];
            var drive = row.Tag as SmbDrive;
            if (drive == null) return;

            using var dlg = new DriveEditDialog(_config.Drives, drive);
            if (ShowOwnedDialog(dlg) == DialogResult.OK)
            {
                Program.CancelStartupMount();
                var next = dlg.Drive;
                var mount = dlg.MountAfterSave;
                (bool success, string message) edit = default;
                var result = await RunOperationAsync(async p =>
                {
                    edit = mount
                        ? await SmbMountService.SwitchMappingAsync(drive, next, _config.RetryCount, _config.RetryIntervalSeconds, p)
                        : SmbMountService.CanSaveEdit(drive, next);
                    return edit.message;
                }, onCompleted: () =>
                {
                    if (!edit.success) return;
                    var index = _config.Drives.IndexOf(drive);
                    _config.Drives[index] = next;
                    try { ConfigManager.Save(_config); }
                    catch (Exception ex)
                    {
                        _config.Drives[index] = drive;
                        throw new IOException(mount ? $"Windows 映射已切换，但配置未保存：{ex.Message}" : ex.Message, ex);
                    }
                    row.Tag = next;
                    row.Cells["Enabled"].Value = next.Enabled;
                    row.Cells["DriveLetter"].Value = $"{next.DriveLetter}:";
                    row.Cells["RemotePath"].Value = next.RemotePath;
                    row.Cells["Username"].Value = next.Username ?? "-";
                    row.Cells["Remark"].Value = next.Remark ?? "";
                    Log("配置已保存");
                });
                if (result != null && (!edit.success || result.StartsWith("操作失败：", StringComparison.Ordinal)))
                    MessageBox.Show(this, result, "未能保存配置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                _ = RunOperationAsync(_ => Task.FromResult("状态已刷新"));
            }
        }

        private async void OnMountSelected(object? sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not SmbDrive drive) return;
            await MountDriveAsync(drive);
        }

        private async Task MountDriveAsync(SmbDrive drive)
        {
            Program.CancelStartupMount();
            await RunOperationAsync(async p => (await SmbMountService.MountWithRetryAsync(drive,
                _config.RetryCount, _config.RetryIntervalSeconds, p)).message);
        }

        private async void OnUnmountSelected(object? sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not SmbDrive drive) return;
            Program.CancelStartupMount();
            await RunOperationAsync(_ => Task.FromResult(SmbMountService.Unmount(drive).message));
        }

        private void OnToggleSelected(object? sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0) return;
            var drive = _grid.SelectedRows[0].Tag as SmbDrive;
            if (drive == null) return;

            drive.Enabled = !drive.Enabled;
            ConfigManager.Save(_config);
            _grid.SelectedRows[0].Cells["Enabled"].Value = drive.Enabled;
        }

        private void OnGridDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0) OnEditDrive();
        }

        private void OnGridCellContentClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Enabled") return;

            var drive = _grid.Rows[e.RowIndex].Tag as SmbDrive;
            if (drive == null) return;

            // grid 只读模式下勾选框不会自动切换，手动取反并写回 cell
            var current = (bool)_grid.Rows[e.RowIndex].Cells["Enabled"].Value!;
            drive.Enabled = !current;
            _grid.Rows[e.RowIndex].Cells["Enabled"].Value = drive.Enabled;
            ConfigManager.Save(_config);
        }

        private DialogResult ShowOwnedDialog(Form dialog)
        {
            _dialogOpen = true;
            try { return dialog.ShowDialog(this); }
            finally { _dialogOpen = false; }
        }

        private void OnSettings(object? sender, EventArgs e) => OpenSettings();

        internal void OpenSettings()
        {
            if (_busy || _dialogOpen) return;
            using var dlg = new SettingsDialog(_config);
            if (ShowOwnedDialog(dlg) == DialogResult.OK)
            {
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
            _busy = busy;
            _grid.Enabled = !busy;
            _btnSettings.Enabled = !busy;
            _btnMountAll.Enabled = !busy;
            _btnUnmountAll.Enabled = !busy;
            _btnAdd.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            _statusLabel.Text = busy ? "正在操作..." : $"共 {_config.Drives.Count} 个配置，就绪";
        }

        private void Log(string message)
        {
            if (IsDisposed) return;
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