using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SmbMounter
{
    /// <summary>
    /// SMB 挂载服务 - 通过 net use 命令管理网络驱动器
    /// </summary>
    public class SmbMountService
    {
        // 中文 Windows 系统 net use 输出编码为 GBK (codepage 936)
        // .NET 8 的 Encoding.Default 始终返回 UTF-8，必须显式用 GetEncoding(936)
        private static readonly Encoding Gbk = Encoding.GetEncoding(936);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetVolumeLabel(string lpRootPathName, string? lpVolumeName);

        /// <summary>设置驱动器在资源管理器中显示的名称</summary>
        public static bool SetDriveLabel(string driveLetter, string? label)
        {
            if (string.IsNullOrWhiteSpace(label)) return false;
            try
            {
                var rootPath = $"{driveLetter}:\\";
                return SetVolumeLabel(rootPath, label);
            }
            catch { return false; }
        }

        /// <summary>获取驱动器显示名称（有备注用备注，否则用盘符）</summary>
        private static string DisplayName(SmbDrive drive)
        {
            return !string.IsNullOrWhiteSpace(drive.Remark)
                ? drive.Remark
                : $"{drive.DriveLetter}:";
        }

        /// <summary>挂载单个驱动器，返回是否成功</summary>
        public static (bool success, string message) Mount(SmbDrive drive)
        {
            if (string.IsNullOrWhiteSpace(drive.DriveLetter) || string.IsNullOrWhiteSpace(drive.RemotePath))
                return (false, "盘符或路径不能为空");

            // 先尝试卸载已有映射（忽略错误）
            Unmount(drive.DriveLetter);

            var sb = new StringBuilder();
            sb.Append($"use {drive.DriveLetter}: \"{drive.RemotePath}\"");

            if (!string.IsNullOrWhiteSpace(drive.Username))
            {
                sb.Append($" \"{drive.Password ?? ""}\"");
                sb.Append($" /user:\"{drive.Username}\"");
            }
            else
            {
                sb.Append(" /persistent:no");
            }

            sb.Append(" /persistent:no");

            return RunNet(sb.ToString());
        }

        /// <summary>卸载驱动器</summary>
        public static (bool success, string message) Unmount(string driveLetter)
        {
            return RunNet($"use {driveLetter}: /delete /y");
        }

        /// <summary>设置系统全局 persistent:no，防止 Windows 自动恢复映射</summary>
        public static void SetPersistentNo()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "net",
                    Arguments = "use /persistent:no",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Gbk,
                    StandardErrorEncoding = Gbk,
                };
                using var proc = Process.Start(psi)!;
                proc.WaitForExit(5000);
            }
            catch { }
        }

        /// <summary>检查驱动器是否已挂载</summary>
        public static bool IsMounted(string driveLetter)
        {
            var (_, output) = RunNet($"use {driveLetter}:");
            return output.Contains("远程名称") || output.Contains("Remote name") ||
                   output.Contains("状态") || output.Contains("OK") ||
                   output.Contains(driveLetter + ":");
        }

        /// <summary>获取所有已挂载的网络驱动器</summary>
        public static List<string> GetMountedDrives()
        {
            var (_, output) = RunNet("use");
            var drives = new List<string>();
            foreach (var line in output.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length > 1 && trimmed[1] == ':')
                {
                    drives.Add(trimmed.Substring(0, 1).ToUpper());
                }
            }
            return drives;
        }

        /// <summary>带重试的挂载</summary>
        public static async Task<(bool success, string message)> MountWithRetryAsync(
            SmbDrive drive, int retryCount, int retryIntervalSeconds,
            IProgress<string>? progress = null,
            CancellationToken ct = default)
        {
            for (int i = 0; i <= retryCount; i++)
            {
                if (ct.IsCancellationRequested)
                    return (false, "已取消");

                if (i > 0)
                {
                    progress?.Report($"第 {i}/{retryCount} 次重试，等待 {retryIntervalSeconds} 秒...");
                    await Task.Delay(retryIntervalSeconds * 1000, ct);
                }

                var attempt = i + 1;
                progress?.Report($"正在挂载 {DisplayName(drive)}（第 {attempt} 次）...");
                var (ok, msg) = Mount(drive);

                if (ok)
                {
                    // 挂载成功后，用备注名设置盘符标签（在资源管理器中显示）
                    if (!string.IsNullOrWhiteSpace(drive.Remark))
                        SetDriveLabel(drive.DriveLetter, drive.Remark);
                    progress?.Report($"✓ {DisplayName(drive)} 挂载成功");
                    return (true, msg);
                }

                progress?.Report($"✗ {DisplayName(drive)}: {msg}");
                if (i == retryCount)
                    return (false, $"挂载失败（已重试 {retryCount} 次）: {msg}");
            }

            return (false, "未知错误");
        }

        /// <summary>批量挂载所有已启用的驱动器</summary>
        public static async Task MountAllAsync(AppConfig config,
            IProgress<string>? progress = null,
            CancellationToken ct = default)
        {
            var drives = config.Drives.Where(d => d.Enabled).ToList();
            if (drives.Count == 0)
            {
                progress?.Report("没有需要挂载的驱动器");
                return;
            }

            progress?.Report($"开始挂载 {drives.Count} 个驱动器...");

            foreach (var drive in drives)
            {
                if (ct.IsCancellationRequested) break;

                // 先检查是否已挂载
                if (IsMounted(drive.DriveLetter))
                {
                    // 已挂载，但可能标签不对，重新设置
                    if (!string.IsNullOrWhiteSpace(drive.Remark))
                        SetDriveLabel(drive.DriveLetter, drive.Remark);
                    progress?.Report($"⊙ {DisplayName(drive)} 已挂载，跳过");
                    continue;
                }

                await MountWithRetryAsync(drive, config.RetryCount,
                    config.RetryIntervalSeconds, progress, ct);
            }

            progress?.Report("全部挂载操作完成");
        }

        /// <summary>批量卸载所有已配置的驱动器</summary>
        public static void UnmountAll(List<SmbDrive> drives, IProgress<string>? progress = null)
        {
            foreach (var drive in drives.Where(d => d.Enabled))
            {
                if (!IsMounted(drive.DriveLetter))
                {
                    progress?.Report($"⊙ {DisplayName(drive)} 未挂载，跳过");
                    continue;
                }

                var (ok, msg) = Unmount(drive.DriveLetter);
                progress?.Report(ok ? $"✓ {DisplayName(drive)} 已卸载" : $"✗ {DisplayName(drive)}: {msg}");
            }
        }

        // ─── 内部工具 ──────────────────────────────────

        private static (bool success, string output) RunNet(string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "net",
                    Arguments = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Gbk,
                    StandardErrorEncoding = Gbk,
                };

                using var proc = Process.Start(psi)!;
                var output = proc.StandardOutput.ReadToEnd();
                var error = proc.StandardError.ReadToEnd();
                proc.WaitForExit(15000);

                if (proc.ExitCode == 0)
                    return (true, output);

                return (false, string.IsNullOrWhiteSpace(error) ? output : error);
            }
            catch (Exception ex)
            {
                return (false, $"执行 net 命令失败: {ex.Message}");
            }
        }
    }
}
