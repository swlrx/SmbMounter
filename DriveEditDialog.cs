namespace SmbMounter
{
    /// <summary>
    /// 驱动器编辑/添加对话框
    /// </summary>
    public class DriveEditDialog : Form
    {
        public SmbDrive Drive { get; private set; }
        private readonly SmbDrive? _existing;
        internal bool MountAfterSave { get; private set; }

        private readonly TextBox _txtDriveLetter;
        private readonly TextBox _txtRemotePath;
        private readonly TextBox _txtUsername;
        private readonly TextBox _txtPassword;
        private readonly TextBox _txtRemark;
        private readonly CheckBox _chkEnabled;

        private readonly IReadOnlyList<SmbDrive> _drives;

        public DriveEditDialog(IReadOnlyList<SmbDrive> drives, SmbDrive? existing = null)
            : this(drives, existing, null) { }

        internal DriveEditDialog(IReadOnlyList<SmbDrive> drives, SmbDrive? existing, SmbDrive? template)
        {
            _drives = drives;
            _existing = existing;
            existing ??= new SmbDrive
            {
                DriveLetter = GetNextAvailableLetter(drives),
                RemotePath = template?.RemotePath ?? "",
                Username = template?.Username,
                Password = template?.Password,
                Remark = template?.Remark,
                Enabled = template?.Enabled ?? true,
            };
            Drive = existing;
            #region 初始化窗体
            Text = template != null ? "复制配置" : _existing != null ? "编辑驱动器" : "添加驱动器";
            Size = new Size(540, 450);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9F);

            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20),
                ColumnCount = 2,
                RowCount = 9,
                AutoSize = true,
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            int row = 0;

            // 盘符
            _txtDriveLetter = new TextBox { Text = existing.DriveLetter, MaxLength = 1, Width = 40 };
            AddRow(panel, row++, "盘符:", _txtDriveLetter);
            var tip = new Label { Text = "例如: Z", ForeColor = Color.Gray, Font = new Font(Font, FontStyle.Italic) };
            panel.Controls.Add(tip, 1, row++);

            // SMB 路径
            _txtRemotePath = new TextBox { Text = existing.RemotePath, Dock = DockStyle.Fill };
            var browse = new Button { Text = "浏览共享", AutoSize = true, Anchor = AnchorStyles.Left };
            browse.Click += async (_, _) => await BrowseSharesAsync(browse);
            var pathPanel = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pathPanel.Controls.Add(_txtRemotePath, 0, 0);
            pathPanel.Controls.Add(browse, 1, 0);
            AddRow(panel, row++, "SMB 路径:", pathPanel);
            var tip2 = new Label { Text = @"可先填服务器地址（如 192.168.1.100）再浏览共享", AutoSize = true, ForeColor = Color.Gray };
            panel.Controls.Add(tip2, 1, row++);

            // 用户名
            _txtUsername = new TextBox { Text = existing.Username ?? "", Width = 280 };
            AddRow(panel, row++, "用户名:", _txtUsername);

            // 密码
            _txtPassword = new TextBox
            {
                Text = existing.Password ?? "",
                Width = 280,
                UseSystemPasswordChar = true,
            };
            AddRow(panel, row++, "密码:", _txtPassword);

            // 备注
            _txtRemark = new TextBox { Text = existing.Remark ?? "", Width = 280 };
            AddRow(panel, row++, "备注:", _txtRemark);

            // 启用
            _chkEnabled = new CheckBox { Checked = existing.Enabled, Text = "启用此驱动器" };
            panel.Controls.Add(_chkEnabled, 0, row);
            panel.SetColumnSpan(_chkEnabled, 2);

            // ── 底部按钮 ──
            var btnPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 50,
                Padding = new Padding(10),
            };

            var btnCancel = new Button { Text = "取消", Size = new Size(80, 32), DialogResult = DialogResult.Cancel };
            var btnOk = new Button
            {
                Text = "确定",
                Size = new Size(80, 32),
                BackColor = Color.FromArgb(51, 153, 255),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
            };
            btnOk.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 120, 220);
            btnOk.Click += OnOk;

            btnPanel.Controls.Add(btnCancel);
            btnPanel.Controls.Add(btnOk);
            var btnMount = new Button { Text = "保存并挂载", Size = new Size(100, 32) };
            btnMount.Click += (_, _) => SaveDrive(mountAfterSave: true);
            btnPanel.Controls.Add(btnMount);

            Controls.Add(panel);
            Controls.Add(btnPanel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            #endregion
        }

        private async Task BrowseSharesAsync(Button browse)
        {
            var root = SmbShareBrowser.GetServerRoot(_txtRemotePath.Text);
            if (root == null)
            {
                MessageBox.Show(this, @"请输入服务器名称、IP 或 \\服务器。", "浏览共享", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            browse.Enabled = _txtRemotePath.Enabled = false;
            browse.Text = "正在查询…";
            try
            {
                var shares = await Task.Run(() => SmbShareBrowser.ListShares(root));
                if (IsDisposed || !Visible) return;
                if (shares.Length == 0)
                {
                    MessageBox.Show(this, "当前 Windows 会话未发现可列出的共享文件夹。已知共享名时仍可手动填写路径。", "浏览共享");
                    return;
                }

                using var picker = new Form
                {
                    Text = $"选择共享 — {root}", ClientSize = new Size(440, 300),
                    StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                    ShowInTaskbar = false,
                };
                var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
                list.Items.AddRange(shares);
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40 };
                var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
                var choose = new Button { Text = "选择", AutoSize = true, DialogResult = DialogResult.OK, Enabled = false };
                buttons.Controls.AddRange([cancel, choose]);
                picker.Controls.Add(list);
                picker.Controls.Add(buttons);
                picker.CancelButton = cancel;
                picker.AcceptButton = choose;
                list.SelectedIndexChanged += (_, _) => choose.Enabled = list.SelectedIndex >= 0;
                list.MouseDoubleClick += (_, e) =>
                {
                    if (list.IndexFromPoint(e.Location) >= 0) choose.PerformClick();
                };
                if (picker.ShowDialog(this) == DialogResult.OK && list.SelectedItem is string share)
                    _txtRemotePath.Text = share;
            }
            catch (Exception ex)
            {
                if (!IsDisposed && Visible)
                    MessageBox.Show(this, $"无法列出共享：{ex.Message}\n\n浏览使用当前 Windows 会话。可先在资源管理器登录该服务器再重试，或手动填写共享路径。", "浏览共享", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!IsDisposed)
                {
                    browse.Enabled = _txtRemotePath.Enabled = true;
                    browse.Text = "浏览共享";
                }
            }
        }

        private void OnOk(object? sender, EventArgs e) => SaveDrive(mountAfterSave: false);

        private void SaveDrive(bool mountAfterSave)
        {
            var letter = _txtDriveLetter.Text.Trim().ToUpperInvariant();
            if (!SmbMountService.IsValidLetter(letter))
            {
                MessageBox.Show("盘符必须是 D-Z 之间的单个字母", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var path = _txtRemotePath.Text.Trim();
            if (!SmbMountService.IsSharePath(path))
            {
                MessageBox.Show(this, @"挂载需要 \\服务器\共享名。只有服务器地址时，请先点击「浏览共享」。", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_drives.Any(d => !ReferenceEquals(d, _existing) &&
                string.Equals(d.DriveLetter, letter, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("此盘符已在配置中使用", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Drive = new SmbDrive
            {
                DriveLetter = letter, RemotePath = path,
                Username = string.IsNullOrWhiteSpace(_txtUsername.Text) ? null : _txtUsername.Text.Trim(),
                Password = _txtPassword.Text.Length == 0 ? null : _txtPassword.Text,
                Remark = string.IsNullOrWhiteSpace(_txtRemark.Text) ? null : _txtRemark.Text.Trim(),
                Enabled = _chkEnabled.Checked,
            };

            MountAfterSave = mountAfterSave;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static void AddRow(TableLayoutPanel panel, int row, string label, Control input)
        {
            panel.Controls.Add(new Label { Text = label, TextAlign = ContentAlignment.MiddleRight, AutoSize = true }, 0, row);
            panel.Controls.Add(input, 1, row);
        }

        /// <summary>获取下一个可用的盘符</summary>
        private static string GetNextAvailableLetter(IEnumerable<SmbDrive> drives)
        {
            var used = new HashSet<string>(Environment.GetLogicalDrives()
                .Select(d => d.Substring(0, 1)).Concat(drives.Select(d => d.DriveLetter)), StringComparer.OrdinalIgnoreCase);

            for (char c = 'Z'; c >= 'D'; c--)
            {
                if (!used.Contains(c.ToString()))
                    return c.ToString();
            }
            return "";
        }
    }
}