using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace PopMiMi;

internal sealed record AppUpdate(Version Version, string FileName, Uri DownloadUrl, long Size, string Sha256);

internal static class AppUpdates
{
    private const string Repository = "knsrz/PopMiMi";
    private const long MaximumInstallerBytes = 256 * 1024 * 1024;
    private static readonly HttpClient client = new();

    internal const string ReleasesUrl = "https://github.com/" + Repository + "/releases";
    internal static Version CurrentVersion { get; } = typeof(AppUpdates).Assembly.GetName().Version!;
    internal static string VersionLabel { get; } = CurrentVersion.ToString(3);

    internal static async Task<AppUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd($"PopMiMi/{VersionLabel}");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new InvalidDataException("GitHub 暂时限制了更新查询，请稍后重试。");
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("GitHub 暂无正式发布，请稍后重试。");
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        using var release = await JsonDocument.ParseAsync(stream, cancellationToken: deadline.Token).ConfigureAwait(false);
        return FindUpdate(release.RootElement, CurrentVersion, RuntimeInformation.OSArchitecture);
    }

    internal static AppUpdate? FindUpdate(JsonElement release, Version current, Architecture architecture)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            return null;

        var tag = release.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != $"v{version.ToString(3)}")
            throw new InvalidDataException("GitHub 发布版本格式无效。");
        if (version <= new Version(current.Major, current.Minor, current.Build))
            return null;

        string rid = architecture switch
        {
            Architecture.Arm64 => "win-arm64",
            Architecture.X64 => "win-x64",
            _ => throw new InvalidDataException("当前 Windows 架构没有可用的安装包。")
        };
        string fileName = $"PopMiMi-{tag}-{rid}-Setup.exe";
        string expectedUrl = $"{ReleasesUrl}/download/{tag}/{fileName}";
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != fileName)
                continue;

            var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            var size = asset.GetProperty("size").GetInt64();
            if (asset.GetProperty("state").GetString() != "uploaded" ||
                asset.GetProperty("browser_download_url").GetString() != expectedUrl ||
                size <= 0 || size > MaximumInstallerBytes ||
                digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                !digest.Skip(7).All(Uri.IsHexDigit))
                throw new InvalidDataException("新版安装包信息不完整，暂时无法在应用内下载。");

            return new AppUpdate(version, fileName, new Uri(expectedUrl), size, digest[7..]);
        }

        throw new InvalidDataException($"v{version.ToString(3)} 暂未提供此 Windows 架构的安装包。");
    }

    internal static async Task<string> DownloadAsync(AppUpdate update, IProgress<int> progress, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(8));
        var token = deadline.Token;
        var directory = Directory.CreateTempSubdirectory("PopMiMi-Update-");
        string path = Path.Combine(directory.FullName, update.FileName);
        try
        {
            using var response = await client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await VerifyAndWriteAsync(source, file, update, progress, token).ConfigureAwait(false);
            return path;
        }
        catch
        {
            RemoveDownload(path);
            throw;
        }
    }

    internal static async Task VerifyAndWriteAsync(Stream source, Stream destination, AppUpdate update,
        IProgress<int> progress, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        int percentage = 0;
        while (true)
        {
            int count = await source.ReadAsync(buffer, token).ConfigureAwait(false);
            if (count == 0)
                break;
            total += count;
            if (total > update.Size)
                throw new InvalidDataException("安装包大小与 GitHub 发布记录不符，请重新检查更新。");
            await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            hash.AppendData(buffer, 0, count);
            int next = (int)(100 * total / update.Size);
            if (next != percentage)
            {
                percentage = next;
                progress.Report(next);
            }
        }

        if (total != update.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("安装包校验失败，请重试。");
    }

    internal static void CleanPreviousDownloads(string temporaryRoot)
    {
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            var root = new DirectoryInfo(temporaryRoot);
            foreach (var directory in root.GetDirectories("PopMiMi-Update-*", options))
            {
                foreach (var file in directory.GetFiles("PopMiMi-v*-Setup.exe", options))
                {
                    if (System.Text.RegularExpressions.Regex.IsMatch(file.Name,
                        @"^PopMiMi-v[0-9]+\.[0-9]+\.[0-9]+-win-(arm64|x64)-Setup\.exe$"))
                        _ = RemoveWhenReleasedAsync(file.FullName);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static async Task RemoveWhenReleasedAsync(string path)
    {
        // Setup may start the upgraded application before releasing its own executable.
        for (int attempt = 0; attempt < 6; attempt++)
        {
            RemoveDownload(path);
            if (!File.Exists(path))
                return;
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }

    internal static void RemoveDownload(string path)
    {
        try
        {
            File.Delete(path);
            Directory.Delete(Path.GetDirectoryName(path)!);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
