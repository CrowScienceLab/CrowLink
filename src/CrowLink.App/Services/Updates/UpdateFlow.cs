using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using Windows.Services.Store;

namespace CrowLink.Services.Updates;

internal static class UpdateFlow
{
    private static bool _busy;
    private const string Title = "CrowLink 업데이트";
    internal static string ButtonLabel => UpdateService.IsPackagedInstallation
        ? "업데이트 확인 · Microsoft Store" : "업데이트 확인 · GitHub";

    internal static async Task RunAsync(Window owner, bool manual)
    {
        if (_busy)
        {
            if (manual) MessageBox.Show(owner, "이미 업데이트를 확인하거나 다운로드하고 있습니다.", Title);
            return;
        }
        _busy = true;
        var accepted = false;
        var store = UpdateService.IsPackagedInstallation;
        var channel = store ? "Microsoft Store" : "GitHub";
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, EventArgs args) => cancellation.Cancel();
        owner.Closed += Cancel;
        try
        {
            var handle = new WindowInteropHelper(owner).Handle;
            var result = await UpdateService.CheckAsync(cancellation.Token, handle);
            if (!owner.IsVisible) return;
            if (!UpdateService.ShouldPromptAtStartup(result))
            {
                if (result.State != UpdateCheckState.Current)
                    throw new InvalidOperationException("최신 릴리스 정보를 확인할 수 없습니다.");
                if (manual) MessageBox.Show(owner, $"{channel} 기준 최신 버전입니다.", Title);
                return;
            }
            var prompt = store
                ? "Microsoft Store에서 업데이트를 다운로드하고 설치하시겠습니까? 설치 중 앱이 종료될 수 있습니다."
                : $"GitHub에서 CrowLink {result.LatestVersion} 설치 파일을 다운로드하시겠습니까? 파일 확인 후 설치 여부를 선택합니다.";
            if (MessageBox.Show(owner, prompt, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            accepted = true;
            if (store)
            {
                var context = StoreContext.GetDefault();
                WinRT.Interop.InitializeWithWindow.Initialize(context, handle);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync().AsTask(timeout.Token);
                if (updates.Count == 0) { MessageBox.Show(owner, "이미 최신 버전입니다.", Title); return; }
                var installed = await context.RequestDownloadAndInstallStorePackageUpdatesAsync(updates);
                if (!owner.IsVisible || installed.OverallState == StorePackageUpdateState.Canceled) return;
                if (installed.OverallState != StorePackageUpdateState.Completed)
                    throw new InvalidOperationException($"Store 설치 상태 · {installed.OverallState}");
                MessageBox.Show(owner, "설치가 완료됐습니다. CrowLink를 다시 시작하세요.", Title);
                return;
            }

            var progress = new Window
            {
                Owner = owner, Title = Title, Width = 380, Height = 124, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
                Content = new System.Windows.Controls.TextBlock { Margin = new Thickness(18),
                    Text = "GitHub에서 설치 파일을 내려받고 확인하고 있습니다.\n창을 닫으면 취소됩니다." }
            };
            progress.Closed += Cancel;
            progress.Show();
            string path;
            try { path = await DownloadAsync(result, cancellation.Token); }
            finally { progress.Closed -= Cancel; if (progress.IsVisible) progress.Close(); }
            if (!owner.IsVisible || cancellation.IsCancellationRequested) return;
            if (MessageBox.Show(owner, $"SHA-256 확인 완료\n{path}\n\n설치 프로그램을 실행하시겠습니까? 설치 전 진행 중인 전송을 마쳐 주세요.",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!owner.IsVisible || (!accepted && !manual)) return;
            var url = store ? UpdateService.StoreProductUrl : UpdateService.ReleasesUrl;
            var help = store ? "Microsoft Store 라이브러리에서 업데이트를 확인할 수 있습니다." : "GitHub 릴리스에서 설치 파일을 받을 수 있습니다.";
            if (MessageBox.Show(owner, $"{channel} 업데이트를 완료하지 못했습니다.\n{ex.Message}\n\n{help}\n공식 페이지를 여시겠습니까?",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
                catch (Exception) { MessageBox.Show(owner, $"브라우저에서 다음 주소를 여세요.\n{url}", Title); }
            }
        }
        finally { owner.Closed -= Cancel; _busy = false; }
    }

    internal static string ReadHash(string manifest, string name)
    {
        var matches = manifest.Split('\n').Select(line => line.Trim().TrimStart('\uFEFF'))
            .Where(line => line.Length == 66 + name.Length && line[64..] == "  " + name).ToArray();
        if (matches.Length != 1 || !matches[0][..64].All(Uri.IsHexDigit))
            throw new InvalidDataException("설치 파일의 SHA-256 목록을 확인할 수 없습니다.");
        return matches[0][..64];
    }

    internal static async Task<string> DownloadAsync(UpdateCheckResult result, CancellationToken token)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(4), MaxResponseContentBufferSize = 65536 };
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrowLink", "Updates");
        return await DownloadGitHubAsync(result, client, root, token);
    }

    internal static async Task<string> DownloadGitHubAsync(UpdateCheckResult result, HttpClient client, string root, CancellationToken token)
    {
        if (UpdateService.IsPackagedInstallation || result.State != UpdateCheckState.UpdateAvailable ||
            result.LatestVersion is not { } version || version <= AppIdentity.Version ||
            result.InstallerUrl != UpdateService.InstallerUrl(version))
            throw new InvalidDataException("릴리스 버전과 설치 파일 주소가 일치하지 않습니다.");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CrowLink/" + AppIdentity.Version);
        var name = $"CrowLink-{version}-Setup-win-x64.exe";
        var manifest = await client.GetStringAsync(UpdateService.AssetRoot(version) + $"SHA256-v{version}.txt", token);
        var expected = ReadHash(manifest, name);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(4));
        using var input = await client.GetStreamAsync(result.InstallerUrl, limit.Token);
        var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        var partial = file + ".partial";
        try
        {
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                int count;
                while ((count = await input.ReadAsync(buffer, limit.Token)) > 0)
                {
                    if (output.Position + count > 512L * 1024 * 1024) throw new InvalidDataException("설치 파일이 너무 큽니다.");
                    await output.WriteAsync(buffer.AsMemory(0, count), limit.Token);
                }
                output.Position = 0;
                var actual = Convert.ToHexString(await SHA256.HashDataAsync(output, limit.Token));
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("검증에 실패해 설치를 중단했습니다.");
            }
            File.Move(partial, file);
            return file;
        }
        finally { File.Delete(partial); }
    }
}
