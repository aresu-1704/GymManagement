using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GymManagement.Services;

public record UpdateInfo(string TagName, string Version, string ReleaseUrl, string? Notes);

/// <summary>
/// Kiểm tra phiên bản mới từ GitHub Releases của repo công khai.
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
        try
        {
            using var response = await Http.GetAsync(LatestReleaseApi, cancellationToken);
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

            return new UpdateInfo(
                tagName,
                parsedVersion.ToString(3),
                releaseUrl,
                GetString(root, "body"));
        }
        catch
        {
            return null;
        }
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
}
