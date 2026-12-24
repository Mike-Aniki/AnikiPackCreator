using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

public sealed class AppUpdateCheckResult
{
    public required string CurrentVersion { get; init; }
    public required string LatestVersion { get; init; }
    public required bool IsUpdateAvailable { get; init; }
    public required string ReleaseUrl { get; init; }
    public string? PortableDownloadUrl { get; init; }
}

public static class AppUpdateService
{
    internal const string RepositoryUrl = "https://github.com/Mike-Aniki/AnikiPackCreator";
    internal const string LatestReleasePageUrl = RepositoryUrl + "/releases/latest";
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/Mike-Aniki/AnikiPackCreator/releases/latest";

    private static readonly HttpClient HttpClient = CreateHttpClient();

    public static async Task<AppUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        using var response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        var root = document.RootElement;
        var tagName = root.TryGetProperty("tag_name", out var tagElement)
            ? tagElement.GetString()
            : null;

        if (!TryParseReleaseVersion(tagName, out var latestVersion, out var latestVersionText))
        {
            throw new InvalidDataException("GitHub returned a release without a valid version tag.");
        }

        var currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
        var currentComparableVersion = new Version(
            Math.Max(0, currentVersion.Major),
            Math.Max(0, currentVersion.Minor),
            Math.Max(0, currentVersion.Build));

        var releaseUrl = root.TryGetProperty("html_url", out var urlElement)
            ? urlElement.GetString()
            : null;

        return new AppUpdateCheckResult
        {
            CurrentVersion = currentComparableVersion.ToString(3),
            LatestVersion = latestVersionText,
            IsUpdateAvailable = latestVersion > currentComparableVersion,
            ReleaseUrl = IsReleaseUrl(releaseUrl) ? releaseUrl! : LatestReleasePageUrl,
            PortableDownloadUrl = GetPortableDownloadUrl(root)
        };
    }

    private static string? GetPortableDownloadUrl(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            if (!asset.TryGetProperty("name", out var name) ||
                !string.Equals(name.GetString(), "AnikiPackCreator-Portable.zip", StringComparison.OrdinalIgnoreCase) ||
                !asset.TryGetProperty("browser_download_url", out var download)) continue;

            var url = download.GetString();
            if (IsReleaseUrl(url)) return url;
        }

        return null;
    }

    private static bool IsReleaseUrl(string? url) => url is not null &&
        url.StartsWith(RepositoryUrl + "/releases/", StringComparison.OrdinalIgnoreCase) &&
        Uri.IsWellFormedUriString(url, UriKind.Absolute);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("AnikiPackCreator-UpdateChecker/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static bool TryParseReleaseVersion(string? tagName, out Version version, out string displayVersion)
    {
        version = new Version(0, 0, 0);
        displayVersion = string.Empty;

        if (string.IsNullOrWhiteSpace(tagName))
        {
            return false;
        }

        var normalized = tagName.Trim();
        if (normalized.StartsWith('v') || normalized.StartsWith('V'))
        {
            normalized = normalized[1..];
        }

        var suffixIndex = normalized.IndexOfAny(['-', '+']);
        if (suffixIndex >= 0)
        {
            normalized = normalized[..suffixIndex];
        }

        var parts = normalized.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts.Length > 4 || parts.Any(part => !int.TryParse(part, out _)))
        {
            return false;
        }

        var comparableParts = parts.Take(3).ToList();
        while (comparableParts.Count < 3)
        {
            comparableParts.Add("0");
        }

        if (!Version.TryParse(string.Join('.', comparableParts), out var parsedVersion) || parsedVersion is null)
        {
            return false;
        }

        version = parsedVersion;
        displayVersion = parsedVersion.ToString(3);
        return true;
    }
}
