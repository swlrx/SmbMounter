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
        private const int UpdateProfile = 1;
        private const int Temporary = 4;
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

        private static bool SameLetter(SmbDrive left, SmbDrive right) =>
            string.Equals(left.DriveLetter, right.DriveLetter, StringComparison.OrdinalIgnoreCase);

        private static bool IsOccupied(string letter) => Environment.GetLogicalDrives().Any(d =>
            d.StartsWith($"{letter}:", StringComparison.OrdinalIgnoreCase));

        internal static (bool success, string message) CanSaveEdit(SmbDrive previous, SmbDrive next)
        {
            if (!IsValidLetter(previous.DriveLetter) || !IsSharePath(previous.RemotePath) ||
                (SameLetter(previous, next) && SamePath(previous.RemotePath, next.RemotePath))) return (true, "");
            var (code, path) = GetConnection(previous.DriveLetter);
            if (code == 0 && SamePath(path, previous.RemotePath))
                return (false, "旧目录仍挂载中，请在编辑页使用「保存并挂载」切换，或先卸载旧目录。");
            if (code is not (0 or ErrorNotConnected))
                return (false, $"无法确认旧映射状态（{code}），请先在资源管理器检查原盘符。");
            return (true, "");
        }

        internal static async Task<(bool success, string message)> SwitchMappingAsync(SmbDrive previous, SmbDrive next,
            int retryCount, int retryIntervalSeconds, IProgress<string>? progress = null)
        {
            if (!IsValidLetter(next.DriveLetter) || !IsSharePath(next.RemotePath))
                return (false, "新盘符或 SMB 共享路径无效");
            var sameLetter = SameLetter(previous, next);
            var (targetCode, targetPath) = GetConnection(next.DriveLetter);
            var targetIsNew = targetCode == 0 && SamePath(targetPath, next.RemotePath);
            var targetIsOld = sameLetter && targetCode == 0 && IsSharePath(previous.RemotePath) && SamePath(targetPath, previous.RemotePath);
            if (!targetIsNew && !targetIsOld && (targetCode != ErrorNotConnected || IsOccupied(next.DriveLetter)))
                return (false, $"{next.DriveLetter}: 无法用于新共享（当前：{DescribeStatus(next, targetCode, targetPath)}），未断开原映射。");
            if (sameLetter && targetIsNew) return (true, "Windows 已挂载到目标共享");

            var removed = false;
            var persistent = false;
            if (IsValidLetter(previous.DriveLetter) && IsSharePath(previous.RemotePath))
            {
                var (oldCode, oldPath) = sameLetter ? (targetCode, targetPath) : GetConnection(previous.DriveLetter);
                if (oldCode == 0 && SamePath(oldPath, previous.RemotePath))
                {
                    persistent = IsRemembered(previous);
                    var old = Unmount(previous, forget: persistent);
                    if (!old.success) return (false, $"旧目录未断开，未挂载新目录：{old.message}");
                    removed = true;
                    progress?.Report($"已断开旧映射 {previous.DriveLetter}: {previous.RemotePath}");
                }
                else if (oldCode is not (0 or ErrorNotConnected))
                    return (false, $"无法确认旧映射状态（{oldCode}），未切换。");
            }

            var result = await MountWithRetryAsync(next, retryCount, retryIntervalSeconds, progress, remember: persistent && !targetIsNew);
            if (result.success || !removed) return result;
            var restored = Mount(previous, persistent);
            return (false, $"新目录挂载失败：{result.message}。" +
                (restored.success ? "已恢复旧映射。" : $"旧映射恢复失败：{restored.message}。"));
        }

        private static bool IsRemembered(SmbDrive drive)
        {
            if (!OperatingSystem.IsWindows()) return false;
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Network\{drive.DriveLetter}");
            return key?.GetValue("RemotePath") is string path && SamePath(path, drive.RemotePath);
        }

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
            return DescribeStatus(drive, code, path);
        }

        private static string DescribeStatus(SmbDrive drive, int code, string path)
        {
            return code switch
            {
                0 => SamePath(path, drive.RemotePath) ? "✅ 已挂载" : $"已映射到：{path}",
                ErrorNotConnected => IsOccupied(drive.DriveLetter) ? "盘符已被占用" : "⬜ 未挂载",
                1201 => "网络映射已断开，请在资源管理器检查",
                _ => $"状态未知 ({code})",
            };
        }

        private static (bool success, string message) Result(int code) =>
            code == 0 ? (true, "") : (false, $"{new Win32Exception(code).Message}（{code}）");

        private static (bool success, string message, bool retry) Mount(SmbDrive drive, bool remember = false)
        {
            if (!IsValidLetter(drive.DriveLetter) || !IsSharePath(drive.RemotePath))
                return (false, "盘符或 SMB 共享路径无效", false);

            var (code, path) = GetConnection(drive.DriveLetter);
            if (code == 0)
                return SamePath(path, drive.RemotePath)
                    ? (true, "已挂载，跳过", false)
                    : (false, $"{drive.DriveLetter}: 当前映射到 {path}，不会自动替换", false);
            if (code == 1201) return (false, "网络映射已断开，请在资源管理器检查", false);
            if (code != ErrorNotConnected) return (false, Result(code).message, true);
            if (IsOccupied(drive.DriveLetter)) return (false, $"{drive.DriveLetter}: 盘符已被占用", false);

            var resource = new NetResource
            {
                Type = ResourceTypeDisk, LocalName = $"{drive.DriveLetter}:", RemoteName = drive.RemotePath,
            };
            var username = string.IsNullOrWhiteSpace(drive.Username) ? null : drive.Username;
            code = WNetAddConnection2W(ref resource, username == null ? null : drive.Password ?? "", username,
                remember ? UpdateProfile : Temporary);
            if (code == 0)
            {
                if (!remember) OwnedMappings[drive.DriveLetter] = drive.RemotePath;
                return (true, "挂载成功", false);
            }
            // 盘符占用、凭据冲突和登录失败重试不会解决。
            return (false, Result(code).message, code is not (85 or 86 or 1202 or 1219 or 1326));
        }

        public static (bool success, string message) Unmount(SmbDrive drive)
            => Unmount(drive, forget: false);

        private static (bool success, string message) Unmount(SmbDrive drive, bool forget)
        {
            if (!IsValidLetter(drive.DriveLetter) || !IsSharePath(drive.RemotePath))
                return (false, "盘符或 SMB 共享路径无效");
            var (code, path) = GetConnection(drive.DriveLetter);
            if (code == ErrorNotConnected) return (true, "未挂载，跳过");
            if (code != 0) return Result(code);
            if (!SamePath(path, drive.RemotePath)) return (false, "盘符已映射到其他共享，不会卸载");

            // 有文件打开时返回错误，而不是强行断开。
            code = WNetCancelConnection2W($"{drive.DriveLetter}:", forget ? UpdateProfile : 0, false);
            if (code == 0) OwnedMappings.Remove(drive.DriveLetter);
            return code == 0 ? (true, "已卸载") : Result(code);
        }

        public static async Task<(bool success, string message)> MountWithRetryAsync(
            SmbDrive drive, int retryCount, int retryIntervalSeconds, IProgress<string>? progress = null, CancellationToken ct = default,
            bool remember = false)
        {
            for (int i = 0; ; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (i > 0)
                {
                    progress?.Report($"第 {i}/{retryCount} 次重试，等待 {retryIntervalSeconds} 秒...");
                    await Task.Delay(TimeSpan.FromSeconds(retryIntervalSeconds), ct);
                }
                ct.ThrowIfCancellationRequested();
                progress?.Report($"正在挂载 {DisplayName(drive)}（第 {i + 1} 次）...");
                var (ok, msg, retry) = Mount(drive, remember);
                progress?.Report($"{(ok ? "✓" : "✗")} {DisplayName(drive)}: {msg}");
                if (ok || !retry || i >= retryCount) return (ok, msg);
            }
        }

        public static async Task<string> MountAllAsync(AppConfig config, IProgress<string>? progress = null, CancellationToken ct = default)
        {
            var drives = config.Drives.Where(d => d.Enabled).ToList();
            if (drives.Count == 0) return "没有启用的驱动器";
            var success = 0;
            foreach (var drive in drives)
            {
                if ((await MountWithRetryAsync(drive, config.RetryCount, config.RetryIntervalSeconds, progress, ct)).success)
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