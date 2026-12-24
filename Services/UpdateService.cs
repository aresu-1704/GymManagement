using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GymManagement.Services;

public record UpdateInfo(string TagName, string Version, string ReleaseUrl, string? Notes);

/// <summary>
/// Kiểm tra phiên bản mới từ GitHub Releases; nếu repo private và không có token
/// thì thử đọc tag mới nhất bằng git từ repo local (khi chạy trực tiếp từ source).
/// </summary>
public sealed class UpdateService
{
    public const string Owner = "aresu-1704";
    public const string Repository = "GymManagement";
    public const string ReleasesUrl = $"https://github.com/{Owner}/{Repository}/releases";

    private static readonly Uri LatestReleaseApi =
        new($"https://api.github.com/repos/{Owner}/{Repository}/releases/latest");

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GymManagement-UpdateChecker/1.0");
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Version CurrentVersion =>
        typeof(UpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0, 0);

    public static string CurrentVersionText
    {
        get
        {
            var version = CurrentVersion;
            return $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
        }
    }

    public async Task<UpdateInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        var apiResult = await TryGetFromGitHubApiAsync(cancellationToken);
        if (apiResult != null)
            return apiResult;

        return await TryGetFromGitLsRemoteAsync(cancellationToken);
    }

    private static async Task<UpdateInfo?> TryGetFromGitHubApiAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);

            // Hỗ trợ repo private: đặt biến môi trường GYM_UPDATE_TOKEN (token chỉ cần quyền đọc repo).
            var token = Environment.GetEnvironmentVariable("GYM_UPDATE_TOKEN");
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());

            using var response = await Http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var root = document.RootElement;
            var tagName = GetString(root, "tag_name");
            if (string.IsNullOrWhiteSpace(tagName))
                return null;

            var parsedVersion = ParseVersion(tagName);
            if (parsedVersion == null)
                return null;

            var releaseUrl = GetString(root, "html_url");
            if (string.IsNullOrWhiteSpace(releaseUrl))
                releaseUrl = $"{ReleasesUrl}/tag/{tagName}";

            var notes = GetString(root, "body");

            return new UpdateInfo(tagName, parsedVersion.ToString(3), releaseUrl, notes);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<UpdateInfo?> TryGetFromGitLsRemoteAsync(CancellationToken cancellationToken)
    {
        try
        {
            var repoRoot = FindGitRepositoryRoot();
            if (repoRoot == null)
                return null;

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = "ls-remote --tags --refs origin",
                    WorkingDirectory = repoRoot,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            if (!process.Start())
                return null;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            var output = await process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);
            if (process.ExitCode != 0)
                return null;

            return ParseTagsFromLsRemote(output);
        }
        catch
        {
            return null;
        }
    }

    public static UpdateInfo? ParseTagsFromLsRemote(string output)
    {
        string? latestTag = null;
        Version? latestVersion = null;

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var marker = line.IndexOf("refs/tags/", StringComparison.Ordinal);
            if (marker < 0)
                continue;

            var tag = line[(marker + "refs/tags/".Length)..].Trim();
            if (tag.EndsWith("^{}", StringComparison.Ordinal))
                continue;

            var version = ParseVersion(tag);
            if (version == null)
                continue;

            if (latestVersion == null || version > latestVersion)
            {
                latestVersion = version;
                latestTag = tag;
            }
        }

        if (latestTag == null || latestVersion == null)
            return null;

        return new UpdateInfo(
            latestTag,
            latestVersion.ToString(3),
            $"{ReleasesUrl}/tag/{latestTag}",
            null);
    }

    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        var text = tag.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
            text = text[1..];

        var suffixIndex = text.IndexOfAny(new[] { '-', '+' });
        if (suffixIndex >= 0)
            text = text[..suffixIndex];

        if (!Version.TryParse(text, out var version))
            return null;

        return new Version(
            Math.Max(version.Major, 0),
            Math.Max(version.Minor, 0),
            Math.Max(version.Build, 0),
            Math.Max(version.Revision, 0));
    }

    public static bool IsNewerVersion(string tag, Version currentVersion)
    {
        var latest = ParseVersion(tag);
        if (latest == null)
            return false;

        var current = new Version(
            currentVersion.Major,
            currentVersion.Minor,
            Math.Max(currentVersion.Build, 0),
            Math.Max(currentVersion.Revision, 0));

        return latest > current;
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string? FindGitRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 10 && directory != null; depth++, directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, ".git")))
                return directory.FullName;
        }

        return null;
    }
}
