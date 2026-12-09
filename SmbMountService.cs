using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace SmbMounter
{
    public static class SmbMountService
    {
        private const int ResourceTypeDisk = 1;
        private const int ErrorMoreData = 234;
        private const int ErrorNotConnected = 2250;
        // 只记录本次运行实际建立的映射，退出时不清理原先就存在的映射。
        private static readonly Dictionary<string, string> OwnedMappings = new(StringComparer.OrdinalIgnoreCase);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NetResource
        {
            public int Scope, Type, DisplayType, Usage;
            public string LocalName, RemoteName;
            public string? Comment, Provider;
        }

        [DllImport("mpr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int WNetAddConnection2W(ref NetResource resource, string? password, string? username, int flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int WNetGetConnectionW(string localName, StringBuilder remoteName, ref int length);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int WNetCancelConnection2W(string name, int flags, [MarshalAs(UnmanagedType.Bool)] bool force);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetVolumeLabel(string lpRootPathName, string? lpVolumeName);

        private static string DisplayName(SmbDrive drive) =>
            string.IsNullOrWhiteSpace(drive.Remark) ? $"{drive.DriveLetter}:" : drive.Remark;

        internal static bool IsValidLetter(string? letter) =>
            letter is { Length: 1 } && char.ToUpperInvariant(letter[0]) is >= 'D' and <= 'Z';

        internal static bool IsSharePath(string? path)
        {
            if (path == null || !path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length < 5 || path.IndexOfAny(['"', '/', '\0']) >= 0)
                return false;
            var parts = path[2..].TrimEnd('\\').Split('\\');
            return parts.Length >= 2 && parts.All(p => !string.IsNullOrWhiteSpace(p) && p is not "." and not ".." && p != "?");
        }

        private static bool SamePath(string left, string right) =>
            string.Equals(left.TrimEnd('\\'), right.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        private static (int code, string path) GetConnection(string letter)
        {
            var buffer = new StringBuilder(512);
            var length = buffer.Capacity;
            var code = WNetGetConnectionW($"{letter}:", buffer, ref length);
            if (code == ErrorMoreData)
            {
                buffer = new StringBuilder(length);
                code = WNetGetConnectionW($"{letter}:", buffer, ref length);
            }
            return (code, code == 0 ? buffer.ToString() : "");
        }

        public static string GetStatus(SmbDrive drive)
        {
            if (!IsValidLetter(drive.DriveLetter) || !IsSharePath(drive.RemotePath)) return "配置无效";
            var (code, path) = GetConnection(drive.DriveLetter);
            return code switch
            {
                0 => SamePath(path, drive.RemotePath) ? "✅ 已挂载" : "盘符冲突",
                ErrorNotConnected => Environment.GetLogicalDrives().Any(d =>
                    d.StartsWith($"{drive.DriveLetter}:", StringComparison.OrdinalIgnoreCase)) ? "盘符占用" : "⬜ 未挂载",
                1201 => "连接断开",
                _ => $"状态未知 ({code})",
            };
        }

        private static (bool success, string message) Result(int code) =>
            code == 0 ? (true, "") : (false, $"{new Win32Exception(code).Message}（{code}）");

        private static (bool success, string message, bool retry) Mount(SmbDrive drive)
        {
            if (!IsValidLetter(drive.DriveLetter) || !IsSharePath(drive.RemotePath))
                return (false, "盘符或 SMB 共享路径无效", false);

            var (code, path) = GetConnection(drive.DriveLetter);
            if (code == 0)
                return SamePath(path, drive.RemotePath)
                    ? (true, "已挂载，跳过", false)
                    : (false, $"{drive.DriveLetter}: 已映射到其他共享，不会自动替换", false);

            var resource = new NetResource
            {
                Type = ResourceTypeDisk, LocalName = $"{drive.DriveLetter}:", RemoteName = drive.RemotePath,
            };
            var username = string.IsNullOrWhiteSpace(drive.Username) ? null : drive.Username;
            // flags 为 0：不写入 Windows 的持久映射，也不更改全局默认设置。
            code = WNetAddConnection2W(ref resource, username == null ? null : drive.Password ?? "", username, 0);
            if (code == 0)
            {
                OwnedMappings[drive.DriveLetter] = drive.RemotePath;
                if (!string.IsNullOrWhiteSpace(drive.Remark))
                {
                    try { SetVolumeLabel($"{drive.DriveLetter}:\\", drive.Remark); }
                    catch (EntryPointNotFoundException) { /* 标签不影响挂载 */ }
                }
                return (true, "挂载成功", false);
            }
            // 盘符占用、凭据冲突和登录失败重试不会解决。
            return (false, Result(code).message, code is not (85 or 86 or 1202 or 1219 or 1326));
        }

        public static (bool success, string message) Unmount(SmbDrive drive)
        {
            if (!IsValidLetter(drive.DriveLetter) || !IsSharePath(drive.RemotePath))
                return (false, "盘符或 SMB 共享路径无效");
            var (code, path) = GetConnection(drive.DriveLetter);
            if (code == ErrorNotConnected) return (true, "未挂载，跳过");
            if (code != 0) return Result(code);
            if (!SamePath(path, drive.RemotePath)) return (false, "盘符已映射到其他共享，不会卸载");

            // 有文件打开时返回错误，而不是强行断开。
            code = WNetCancelConnection2W($"{drive.DriveLetter}:", 0, false);
            if (code == 0) OwnedMappings.Remove(drive.DriveLetter);
            return code == 0 ? (true, "已卸载") : Result(code);
        }

        public static async Task<(bool success, string message)> MountWithRetryAsync(
            SmbDrive drive, int retryCount, int retryIntervalSeconds, IProgress<string>? progress = null)
        {
            for (int i = 0; ; i++)
            {
                if (i > 0)
                {
                    progress?.Report($"第 {i}/{retryCount} 次重试，等待 {retryIntervalSeconds} 秒...");
                    await Task.Delay(TimeSpan.FromSeconds(retryIntervalSeconds));
                }
                progress?.Report($"正在挂载 {DisplayName(drive)}（第 {i + 1} 次）...");
                var (ok, msg, retry) = Mount(drive);
                progress?.Report($"{(ok ? "✓" : "✗")} {DisplayName(drive)}: {msg}");
                if (ok || !retry || i >= retryCount) return (ok, msg);
            }
        }

        public static async Task<string> MountAllAsync(AppConfig config, IProgress<string>? progress = null)
        {
            var drives = config.Drives.Where(d => d.Enabled).ToList();
            if (drives.Count == 0) return "没有启用的驱动器";
            var success = 0;
            foreach (var drive in drives)
            {
                if ((await MountWithRetryAsync(drive, config.RetryCount, config.RetryIntervalSeconds, progress)).success)
                    success++;
            }
            return $"挂载完成：{success}/{drives.Count} 项可用";
        }

        public static string UnmountAll(IEnumerable<SmbDrive> drives, IProgress<string>? progress = null)
        {
            var failed = 0;
            foreach (var drive in drives)
            {
                var (ok, msg) = Unmount(drive);
                progress?.Report($"{(ok ? "✓" : "✗")} {DisplayName(drive)}: {msg}");
                if (!ok) failed++;
            }
            return failed == 0 ? "卸载操作完成" : $"有 {failed} 项未能卸载，请查看日志";
        }

        public static string UnmountOwned(IProgress<string> progress) => UnmountAll(
            OwnedMappings.Select(m => new SmbDrive { DriveLetter = m.Key, RemotePath = m.Value }).ToArray(), progress);
    }
}