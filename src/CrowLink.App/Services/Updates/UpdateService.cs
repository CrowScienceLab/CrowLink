using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace CrowLink.Services.Updates;

public static class UpdateService
{
    public const string ReleasesUrl = "https://github.com/CrowScienceLab/CrowLink/releases/latest";
    private const string LatestReleaseApi = "https://api.github.com/repos/CrowScienceLab/CrowLink/releases/latest";
    public const string StoreProductUrl = "https://apps.microsoft.com/detail/9P403J44VCFX";

    public static bool IsPackagedInstallation
    {
        get
        {
            uint length = 0;
            var result = GetCurrentPackageFullName(ref length, IntPtr.Zero);
            return result switch
            {
                15700 => false, // APPMODEL_ERROR_NO_PACKAGE
                122 or 0 => true, // ERROR_INSUFFICIENT_BUFFER / ERROR_SUCCESS
                _ => throw new InvalidOperationException($"Cannot determine update channel: {result}"),
            };
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, IntPtr packageFullName);

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default, nint owner = 0)
    {
        if (IsPackagedInstallation)
        {
            var context = Windows.Services.Store.StoreContext.GetDefault();
            if (owner != 0) WinRT.Interop.InitializeWithWindow.Initialize(context, owner);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync().AsTask(timeout.Token);
            return new UpdateCheckResult(updates.Count > 0 ? UpdateCheckState.StoreUpdateAvailable : UpdateCheckState.Current,
                CurrentVersion, null, StoreProductUrl, null);
        }
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        return await CheckGitHubAsync(client, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<UpdateCheckResult> CheckGitHubAsync(HttpClient client, CancellationToken cancellationToken)
    {
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CrowLink", CurrentVersion.ToString(3)));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await client.GetAsync(LatestReleaseApi, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new UpdateCheckResult(UpdateCheckState.SignInRequired, CurrentVersion, null, ReleasesUrl, null);
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
        var pageUrl = root.TryGetProperty("html_url", out var pageElement) ? pageElement.GetString() : ReleasesUrl;
        var latest = ParseVersion(tag);
        string? installerUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                if (latest != null && name == $"CrowLink-{latest}-Setup-win-x64.exe" &&
                    asset.TryGetProperty("browser_download_url", out var urlElement))
                {
                    if (urlElement.GetString() == InstallerUrl(latest))
                    {
                        installerUrl = urlElement.GetString();
                        break;
                    }
                }
            }
        }

        if (latest is null)
        {
            return new UpdateCheckResult(UpdateCheckState.Unknown, CurrentVersion, null, pageUrl ?? ReleasesUrl, installerUrl);
        }

        var state = latest > CurrentVersion ? UpdateCheckState.UpdateAvailable : UpdateCheckState.Current;
        return new UpdateCheckResult(state, CurrentVersion, latest, pageUrl ?? ReleasesUrl, installerUrl);
    }

    internal static string AssetRoot(Version version) =>
        $"https://github.com/CrowScienceLab/CrowLink/releases/download/v{version}/";

    internal static string InstallerUrl(Version version) =>
        AssetRoot(version) + $"CrowLink-{version}-Setup-win-x64.exe";

    public static string GetDownloadUrl(UpdateCheckResult result)
        => result.State is UpdateCheckState.StoreManaged or UpdateCheckState.StoreUpdateAvailable ? StoreProductUrl
            : result.State == UpdateCheckState.UpdateAvailable && result.LatestVersion is { } version &&
                result.InstallerUrl == InstallerUrl(version) ? result.InstallerUrl
            : IsTrustedReleaseUrl(result.ReleasePageUrl) ? result.ReleasePageUrl : ReleasesUrl;

    public static bool IsTrustedReleaseUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith("/CrowScienceLab/CrowLink/releases/", StringComparison.OrdinalIgnoreCase);


    public static bool ShouldPromptAtStartup(UpdateCheckResult result)
        => result.State == UpdateCheckState.StoreUpdateAvailable || (result.State == UpdateCheckState.UpdateAvailable
            && result.LatestVersion is not null
            && result.LatestVersion > result.CurrentVersion);

    public static bool IsWindowsInstallerAsset(string? name) =>
        name?.EndsWith("-Setup-win-x64.exe", StringComparison.OrdinalIgnoreCase) == true;


    private static Version CurrentVersion => AppIdentity.Version;

    public static Version? ParseVersion(string? value)
    {
        var normalized = value?.Trim().TrimStart('v', 'V').TrimEnd('m', 'M');
        return Version.TryParse(normalized, out var version)
            ? new Version(version.Major, version.Minor, Math.Max(0, version.Build))
            : null;
    }

}
public sealed record UpdateCheckResult(
    UpdateCheckState State,
    Version CurrentVersion,
    Version? LatestVersion,
    string ReleasePageUrl,
    string? InstallerUrl);

public enum UpdateCheckState
{
    Current,
    UpdateAvailable,
    SignInRequired,
    Unknown,
    StoreManaged,
    StoreUpdateAvailable,
}
