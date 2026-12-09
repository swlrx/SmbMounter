namespace SmbMounter
{
    /// <summary>
    /// 驱动器编辑/添加对话框
    /// </summary>
    public class DriveEditDialog : Form
    {
        public SmbDrive Drive { get; }

        private readonly TextBox _txtDriveLetter;
        private readonly TextBox _txtRemotePath;
        private readonly TextBox _txtUsername;
        private readonly TextBox _txtPassword;
        private readonly TextBox _txtRemark;
        private readonly CheckBox _chkEnabled;

        private readonly IReadOnlyList<SmbDrive> _drives;

        public DriveEditDialog(IReadOnlyList<SmbDrive> drives, SmbDrive? existing = null)
        {
            _drives = drives;
            existing ??= new SmbDrive { DriveLetter = GetNextAvailableLetter(drives) };
            Drive = existing;
            #region 初始化窗体
            Text = !string.IsNullOrEmpty(existing.RemotePath) ? "编辑驱动器" : "添加驱动器";
            Size = new Size(440, 450);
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
            _txtRemotePath = new TextBox { Text = existing.RemotePath, Width = 280 };
            AddRow(panel, row++, "SMB 路径:", _txtRemotePath);
            var tip2 = new Label { Text = @"例如: \\192.168.1.100\share", ForeColor = Color.Gray, Font = new Font(Font, FontStyle.Italic) };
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

            Controls.Add(panel);
            Controls.Add(btnPanel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            #endregion
        }

        private void OnOk(object? sender, EventArgs e)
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
                MessageBox.Show(@"请输入有效共享路径，例如 \\服务器\共享名", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_drives.Any(d => !ReferenceEquals(d, Drive) &&
                string.Equals(d.DriveLetter, letter, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("此盘符已在配置中使用", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Drive.DriveLetter = letter;
            Drive.RemotePath = path;
            Drive.Username = string.IsNullOrWhiteSpace(_txtUsername.Text) ? null : _txtUsername.Text.Trim();
            Drive.Password = _txtPassword.Text.Length == 0 ? null : _txtPassword.Text;
            Drive.Remark = string.IsNullOrWhiteSpace(_txtRemark.Text) ? null : _txtRemark.Text.Trim();
            Drive.Enabled = _chkEnabled.Checked;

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