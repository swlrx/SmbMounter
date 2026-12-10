using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;

namespace SmbMounter;

internal static class SmbShareBrowser
{
    private const int MoreData = 234;
    private const uint ShareTypeMask = 0xff;
    private const uint SpecialShare = 0x80000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct ShareInfo
    {
        public IntPtr Name;
        public uint Type;
        public IntPtr Remark;
    }

    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int NetShareEnum(string serverName, uint level, out IntPtr buffer,
        uint preferredLength, out uint entriesRead, out uint totalEntries, ref uint resumeHandle);

    [DllImport("Netapi32.dll", ExactSpelling = true)]
    private static extern int NetApiBufferFree(IntPtr buffer);

    internal static string? GetServerRoot(string input)
    {
        var address = input.Trim();
        if (address.StartsWith(@"\\", StringComparison.Ordinal))
            address = address[2..].Split('\\', 2)[0];
        else if (address.Contains('\\'))
            return null;

        var type = Uri.CheckHostName(address);
        if (type is UriHostNameType.Dns or UriHostNameType.IPv4) return @"\\" + address;
        if (type == UriHostNameType.IPv6 && IPAddress.TryParse(address, out var ipv6))
            return @"\\" + ipv6.ToString().Replace(':', '-').Replace('%', 's') + ".ipv6-literal.net";
        return null;
    }

    internal static string[] ListShares(string root)
    {
        if (GetServerRoot(root) != root) throw new ArgumentException("服务器地址无效。", nameof(root));
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        uint resume = 0;
        var seen = new HashSet<uint> { resume };
        var entrySize = Marshal.SizeOf<ShareInfo>();
        int result;
        do
        {
            // 使用当前 Windows SMB 会话；不建盘符、不替换或断开已有连接。
            result = NetShareEnum(root, 1, out var buffer, uint.MaxValue, out var count, out _, ref resume);
            try
            {
                if (result is not (0 or MoreData)) throw new Win32Exception(result);
                if (count != 0 && buffer == IntPtr.Zero) throw new InvalidDataException("服务器未返回共享数据。");
                for (uint i = 0; i < count; i++)
                {
                    var share = Marshal.PtrToStructure<ShareInfo>(IntPtr.Add(buffer, checked((int)i * entrySize)));
                    if ((share.Type & (ShareTypeMask | SpecialShare)) != 0) continue;
                    var name = Marshal.PtrToStringUni(share.Name);
                    if (string.IsNullOrWhiteSpace(name) || name.EndsWith('$') || name.Contains('\\')) continue;
                    var path = root + "\\" + name;
                    if (SmbMountService.IsSharePath(path)) paths.Add(path);
                }
            }
            finally
            {
                if (buffer != IntPtr.Zero) NetApiBufferFree(buffer);
            }
            if (result == MoreData && !seen.Add(resume))
                throw new InvalidDataException("服务器未能继续返回共享列表。");
        } while (result == MoreData);
        return paths.OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
