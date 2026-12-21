using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using CrowLink.Services.Updates;

internal sealed class UpdateRegression : HttpMessageHandler
{
    private const string Root = "https://github.com/CrowScienceLab/CrowLink/releases/download/v99.0.0/";
    private const string Name = "CrowLink-99.0.0-Setup-win-x64.exe";
    private readonly byte[] _sample = new byte[100000];
    private bool _corrupt;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        HttpContent content = request.RequestUri!.AbsoluteUri switch
        {
            "https://api.github.com/repos/CrowScienceLab/CrowLink/releases/latest" => new StringContent(JsonSerializer.Serialize(new
            {
                tag_name = "v99.0.0",
                assets = new[] { new { name = Name, browser_download_url = Root + Name } }
            })),
            Root + "SHA256-v99.0.0.txt" => new StringContent($"\uFEFF{Convert.ToHexString(SHA256.HashData(_sample))}  {Name}\r\n"),
            Root + Name => new ByteArrayContent(_corrupt ? [1,2,3] : _sample),
            _ => throw new Exception("Unexpected update URL")
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    public static async Task RunAsync()
    {
        var fixture = new UpdateRegression();
        using var client = new HttpClient(fixture) { MaxResponseContentBufferSize = 65536 };
        var root = Path.Combine(Path.GetTempPath(), "CrowLinkUpdate-" + Guid.NewGuid().ToString("N"));
        var result = await UpdateService.CheckGitHubAsync(client, default);
        var store = result with { State = UpdateCheckState.StoreUpdateAvailable };
        if (UpdateService.GetDownloadUrl(store) != UpdateService.StoreProductUrl) throw new Exception("Store channel mismatch");
        try
        {
            var path = await UpdateFlow.DownloadGitHubAsync(result, client, root, default);
            if (!File.ReadAllBytes(path).SequenceEqual(fixture._sample)) throw new Exception("Incorrect download");
            foreach (var rejected in new[] { store, result with { InstallerUrl = Root + "wrong.exe" }, result })
            {
                fixture._corrupt = true;
                try { await UpdateFlow.DownloadGitHubAsync(rejected, client, root, default); throw new Exception("Invalid update accepted"); }
                catch (InvalidDataException) { }
            }
            if (Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length != 1) throw new Exception("Incomplete download retained");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
