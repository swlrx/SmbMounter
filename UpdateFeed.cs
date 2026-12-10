using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace SmbMounter;

internal sealed record UpdatePackage(Version Version, Uri Url, long Size, string Sha256);

internal static class UpdateFeed
{
    private const string ReleaseRoot = "https://github.com/swlrx/SmbMounter/releases/download/";
    private const string Latest = "https://api.github.com/repos/swlrx/SmbMounter/releases/latest";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false });

    internal static async Task<UpdatePackage?> CheckAsync(Version current)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var request = Request(new Uri(Latest));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await Http.SendAsync(request, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
        return ReadRelease(json.RootElement, current);
    }

    internal static UpdatePackage? ReadRelease(JsonElement release, Version current)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString();
        if (tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision != -1 || tag != $"v{version}")
            throw new InvalidDataException("发布版本号无效。");

        if (version <= new Version(current.Major, current.Minor, Math.Max(0, current.Build))) return null;
        var fileName = $"SmbMounter_Setup_{version}.exe";
        var url = new Uri($"{ReleaseRoot}{tag}/{fileName}");
        var matches = release.GetProperty("assets").EnumerateArray()
            .Where(a => a.GetProperty("name").GetString() == fileName).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("新版缺少唯一的 Windows 安装包。");
        var asset = matches[0];
        var digest = asset.TryGetProperty("digest", out var hash) ? hash.GetString() : null;
        if (asset.GetProperty("state").GetString() != "uploaded" ||
            asset.GetProperty("browser_download_url").GetString() != url.AbsoluteUri ||
            !asset.GetProperty("size").TryGetInt64(out long size) || size <= 0 ||
            digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("新版安装包地址、大小或 SHA-256 无效。");
        return new UpdatePackage(version, url, size, digest[7..]);
    }

    private static HttpRequestMessage Request(Uri url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("SmbMounter-Updater/1.0");
        return request;
    }

    internal static async Task DownloadAsync(UpdatePackage package, string path, IProgress<int> progress, CancellationToken ct)
    {
        using var response = await OpenDownloadAsync(package.Url, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != package.Size)
            throw new InvalidDataException("安装包大小与 GitHub 发布记录不符。");
        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var dest = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await CopyVerifiedAsync(source, dest, package, progress, ct).ConfigureAwait(false);
    }

    private static async Task<HttpResponseMessage> OpenDownloadAsync(Uri url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        for (int redirects = 0; ; redirects++)
        {
            using var request = Request(url);
            var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            using (response)
            {
                var location = response.Headers.Location;
                if (redirects >= 3 || location == null || !Uri.TryCreate(url, location, out var next) ||
                    next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0 ||
                    next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("安装包重定向不是受信任的 GitHub 下载地址。");
                url = next;
            }
        }
    }

    internal static async Task CopyVerifiedAsync(Stream source, Stream dest, UpdatePackage package,
        IProgress<int> progress, CancellationToken ct)
    {
        var buffer = new byte[81920];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long copied = 0;
        int last = -1;
        while (true)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(TimeSpan.FromSeconds(30));
            var count = await source.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
            if (count == 0) break;
            if (count > package.Size - copied) throw new InvalidDataException("安装包超过预期大小。");
            await dest.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
            hash.AppendData(buffer, 0, count);
            copied += count;
            int percent = Math.Min(99, (int)(copied * 100d / package.Size));
            if (percent != last) progress.Report(last = percent);
        }
        if (copied != package.Size || !MatchesSha256(hash.GetHashAndReset(), package))
            throw new InvalidDataException("安装包不完整或 SHA-256 校验失败。");
        progress.Report(100);
    }

    internal static bool MatchesSha256(byte[] hash, UpdatePackage package) =>
        string.Equals(Convert.ToHexString(hash), package.Sha256, StringComparison.OrdinalIgnoreCase);
}
