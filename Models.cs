namespace SmbMounter
{
    /// <summary>
    /// 单个 SMB 挂载配置
    /// </summary>
    public class SmbDrive
    {
        /// <summary>是否启用</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>盘符，如 "Z"</summary>
        public string DriveLetter { get; set; } = "";

        /// <summary>SMB 路径，如 \\192.168.1.100\share</summary>
        public string RemotePath { get; set; } = "";

        /// <summary>用户名，空则用当前 Windows 凭据</summary>
        public string? Username { get; set; }

        /// <summary>密码</summary>
        public string? Password { get; set; }

        /// <summary>备注</summary>
        public string? Remark { get; set; }
    }

    /// <summary>
    /// 全局应用配置
    /// </summary>
    public class AppConfig
    {
        /// <summary>保存的驱动器列表</summary>
        public List<SmbDrive> Drives { get; set; } = new();

        /// <summary>开机自启</summary>
        public bool AutoStart { get; set; } = false;

        /// <summary>启动后延迟挂载秒数（等待网络就绪）</summary>
        public int MountDelaySeconds { get; set; } = 10;

        /// <summary>挂载失败重试次数</summary>
        public int RetryCount { get; set; } = 3;

        /// <summary>重试间隔秒数</summary>
        public int RetryIntervalSeconds { get; set; } = 5;

        /// <summary>启动时自动挂载所有已启用的驱动器</summary>
        public bool AutoMountOnStart { get; set; } = true;

        /// <summary>最小化到托盘启动</summary>
        public bool StartMinimized { get; set; } = false;

        /// <summary>挂载成功后显示通知</summary>
        public bool ShowNotificationOnMount { get; set; } = true;
    }
}
