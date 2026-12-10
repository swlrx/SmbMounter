using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace SmbMounter;

internal sealed record UpdatePackage(Version Version, Uri Url, long Size, string Sha256);
internal readonly record struct UpdateProgress(long Transferred, long Total, double BytesPerSecond, bool Verified = false)
{
    internal double Percent => Verified ? 100 : Math.Clamp(Transferred * 100d / Math.Max(1, Total), 0, 99.9);
}

internal static class UpdateFeed
{
    private const string ReleaseRoot = "https://github.com/swlrx/SmbMounter/releases/";
    private const string Manifest = "SmbMounter-update.json";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false });

    internal static async Task<UpdatePackage?> CheckAsync(Version current)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var latest = new Uri(ReleaseRoot + "latest");
        using var request = Request(latest);
        using var redirect = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        var version = ReadLatestVersion(latest, (int)redirect.StatusCode, redirect.Headers.Location);
        if (version <= new Version(current.Major, current.Minor, Math.Max(0, current.Build))) return null;
        using var response = await OpenDownloadAsync(new Uri($"{ReleaseRoot}download/v{version}/{Manifest}"), timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        var buffer = new byte[4097];
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, timeout.Token).ConfigureAwait(false);
        if (length == buffer.Length) throw new InvalidDataException("更新清单过大。");
        using var json = JsonDocument.Parse(buffer.AsMemory(0, length));
        return ReadManifest(json.RootElement, version);
    }

    internal static Version ReadLatestVersion(Uri latest, int status, Uri? location)
    {
        if (status is not (301 or 302 or 303 or 307 or 308) || location == null ||
            !Uri.TryCreate(latest, location, out var target) ||
            !target.AbsoluteUri.StartsWith(ReleaseRoot + "tag/v", StringComparison.Ordinal) ||
            !Version.TryParse(target.AbsoluteUri[(ReleaseRoot.Length + "tag/v".Length)..], out var version) ||
            version.Build < 0 || version.Revision != -1 || target.AbsoluteUri != $"{ReleaseRoot}tag/v{version}")
            throw new InvalidDataException($"无法读取 GitHub 正式版本（HTTP {status}）。请稍后重试。");
        return version;
    }

    internal static UpdatePackage ReadManifest(JsonElement manifest, Version version)
    {
        var fileName = $"SmbMounter_Setup_{version}.exe";
        var digest = manifest.GetProperty("sha256").GetString();
        if (manifest.GetProperty("version").GetString() != version.ToString() ||
            manifest.GetProperty("file").GetString() != fileName ||
            !manifest.GetProperty("size").TryGetInt64(out long size) || size <= 0 ||
            digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("更新清单中的版本、安装包名称、大小或 SHA-256 无效。");
        return new UpdatePackage(version, new Uri($"{ReleaseRoot}download/v{version}/{fileName}"), size, digest);
    }

    private static HttpRequestMessage Request(Uri url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("SmbMounter-Updater/1.0");
        return request;
    }

    internal static async Task DownloadAsync(UpdatePackage package, string path, IProgress<UpdateProgress> progress, CancellationToken ct)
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
        IProgress<UpdateProgress> progress, CancellationToken ct)
    {
        var buffer = new byte[81920];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long copied = 0;
        long sampled = 0;
        double speed = 0;
        var clock = Stopwatch.StartNew();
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
            var elapsed = clock.Elapsed.TotalSeconds;
            if (elapsed >= 0.25 || copied == package.Size)
            {
                if (elapsed >= 0.25) speed = (copied - sampled) / elapsed;
                progress.Report(new(copied, package.Size, speed));
                sampled = copied;
                clock.Restart();
            }
        }
        if (copied != package.Size || !MatchesSha256(hash.GetHashAndReset(), package))
            throw new InvalidDataException("安装包不完整或 SHA-256 校验失败。");
        await dest.FlushAsync(ct).ConfigureAwait(false);
        progress.Report(new(copied, package.Size, 0, Verified: true));
    }

    internal static bool MatchesSha256(byte[] hash, UpdatePackage package) =>
        string.Equals(Convert.ToHexString(hash), package.Sha256, StringComparison.OrdinalIgnoreCase);
}
