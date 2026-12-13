using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace WinToolsLauncher.Services;

public sealed record UpdateCheckResult(
    bool IsSuccess,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? InstallerDownloadUrl,
    string? ReleaseUrl,
    string? ErrorMessage = null);

public static class UpdateService
{
    private const string LatestReleaseApiUrl =
        "https://api.github.com/repos/diegoeguz90/WinToolsPersonalUtilities/releases/latest";

    public static string CurrentVersionString
    {
        get
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            return version is null ? "1.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var current = CurrentVersionString;
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"WinToolsLauncher/{current}");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            using var response = await client.GetAsync(LatestReleaseApiUrl, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    IsSuccess: true,
                    UpdateAvailable: false,
                    CurrentVersion: current,
                    LatestVersion: current,
                    InstallerDownloadUrl: null,
                    ReleaseUrl: "https://github.com/diegoeguz90/WinToolsPersonalUtilities/releases",
                    ErrorMessage: "Aún no hay releases publicados en GitHub.");
            }

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = doc.RootElement;

            var tagName = root.GetProperty("tag_name").GetString() ?? current;
            var latestClean = tagName.TrimStart('v', 'V');
            var releaseUrl = root.TryGetProperty("html_url", out var htmlProp) ? htmlProp.GetString() : null;

            string? installerUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        installerUrl = asset.GetProperty("browser_download_url").GetString();
                        break;
                    }
                }
            }

            var hasUpdate = Version.TryParse(latestClean, out var latestVer) &&
                            Version.TryParse(current, out var currentVer) &&
                            latestVer > currentVer;

            return new UpdateCheckResult(
                IsSuccess: true,
                UpdateAvailable: hasUpdate,
                CurrentVersion: current,
                LatestVersion: latestClean,
                InstallerDownloadUrl: installerUrl,
                ReleaseUrl: releaseUrl);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                IsSuccess: false,
                UpdateAvailable: false,
                CurrentVersion: current,
                LatestVersion: current,
                InstallerDownloadUrl: null,
                ReleaseUrl: null,
                ErrorMessage: ex.Message);
        }
    }

    public static async Task DownloadAndRunInstallerAsync(string downloadUrl, CancellationToken cancellationToken = default)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"WinToolsPersonalUtilities-Setup-{Guid.NewGuid():N}.exe");

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"WinToolsLauncher/{CurrentVersionString}");

        using var response = await client.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using (var fs = File.Create(tempFile))
        {
            await response.Content.CopyToAsync(fs, cancellationToken);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = tempFile,
            Arguments = "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
            UseShellExecute = true
        });
    }
}
