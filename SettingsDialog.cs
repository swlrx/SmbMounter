namespace SmbMounter
{
    /// <summary>
    /// 全局设置对话框
    /// </summary>
    public class SettingsDialog : Form
    {
        public AppConfig Config { get; }

        private readonly CheckBox _chkAutoStart;
        private readonly CheckBox _chkAutoMount;
        private readonly CheckBox _chkMinimized;
        private readonly CheckBox _chkNotification;
        private readonly NumericUpDown _numDelay;
        private readonly NumericUpDown _numRetry;
        private readonly NumericUpDown _numRetryInterval;

        public SettingsDialog(AppConfig config)
        {
            Config = config;
            #region 初始化
            Text = "设置";
            Size = new Size(420, 400);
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
                RowCount = 7,
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // 开机自启
            _chkAutoStart = new CheckBox { Checked = AutoStartHelper.IsAutoStartEnabled(), Text = "开机自动启动" };
            panel.Controls.Add(_chkAutoStart, 0, 0);
            panel.SetColumnSpan(_chkAutoStart, 2);

            // 启动时自动挂载
            _chkAutoMount = new CheckBox { Checked = config.AutoMountOnStart, Text = "启动后自动挂载所有驱动器" };
            panel.Controls.Add(_chkAutoMount, 0, 1);
            panel.SetColumnSpan(_chkAutoMount, 2);

            // 最小化启动
            _chkMinimized = new CheckBox { Checked = config.StartMinimized, Text = "最小化到系统托盘启动" };
            panel.Controls.Add(_chkMinimized, 0, 2);
            panel.SetColumnSpan(_chkMinimized, 2);

            // 通知
            _chkNotification = new CheckBox { Checked = config.ShowNotificationOnMount, Text = "挂载成功后显示通知" };
            panel.Controls.Add(_chkNotification, 0, 3);
            panel.SetColumnSpan(_chkNotification, 2);

            // 延迟
            panel.Controls.Add(new Label { Text = "启动延迟（秒）:", TextAlign = ContentAlignment.MiddleLeft }, 0, 4);
            _numDelay = new NumericUpDown { Minimum = 0, Maximum = 120, Value = config.MountDelaySeconds, Width = 80 };
            panel.Controls.Add(_numDelay, 1, 4);

            // 重试次数
            panel.Controls.Add(new Label { Text = "挂载失败重试次数:", TextAlign = ContentAlignment.MiddleLeft }, 0, 5);
            _numRetry = new NumericUpDown { Minimum = 0, Maximum = 20, Value = config.RetryCount, Width = 80 };
            panel.Controls.Add(_numRetry, 1, 5);

            // 重试间隔
            panel.Controls.Add(new Label { Text = "重试间隔（秒）:", TextAlign = ContentAlignment.MiddleLeft }, 0, 6);
            _numRetryInterval = new NumericUpDown { Minimum = 1, Maximum = 60, Value = config.RetryIntervalSeconds, Width = 80 };
            panel.Controls.Add(_numRetryInterval, 1, 6);

            // ── 按钮 ──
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
                Text = "保存",
                Size = new Size(80, 32),
                BackColor = Color.FromArgb(51, 153, 255),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
            };
            btnOk.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 120, 220);
            btnOk.Click += OnSave;

            btnPanel.Controls.Add(btnCancel);
            btnPanel.Controls.Add(btnOk);

            Controls.Add(panel);
            Controls.Add(btnPanel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            #endregion
        }

        private void OnSave(object? sender, EventArgs e)
        {
            try
            {
                AutoStartHelper.SetAutoStart(_chkAutoStart.Checked);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"设置开机自启失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Config.AutoStart = _chkAutoStart.Checked;
            Config.AutoMountOnStart = _chkAutoMount.Checked;
            Config.StartMinimized = _chkMinimized.Checked;
            Config.ShowNotificationOnMount = _chkNotification.Checked;
            Config.MountDelaySeconds = (int)_numDelay.Value;
            Config.RetryCount = (int)_numRetry.Value;
            Config.RetryIntervalSeconds = (int)_numRetryInterval.Value;

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}