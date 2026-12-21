using System.Diagnostics;
using System.IO;
using System.Text.Json;
using CrowLink.Services.Mobile;
using CrowLink.Services.Settings;

internal static class MobileCacheRegression
{
    public static async Task CrashChildAsync(string root)
    {
        var chat = new MobileChatService(new AppSettings { ReceiveFolder = root }); var session = Guid.NewGuid();
        await chat.BeginAsync(session, _ => Task.CompletedTask); var id = Guid.NewGuid();
        await chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatOffer", id, name = "unsaved.pdf", size = 3, kind = "file" }), session);
        await chat.DecideAsync(id, true);
        await chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatChunk", id, offset = 0, data = "AQ==" }), session);
        await File.WriteAllTextAsync(Path.Combine(root, "ready.tmp"), chat.CacheDirectory);
        File.Move(Path.Combine(root, "ready.tmp"), Path.Combine(root, "ready.txt"));
        await Task.Delay(Timeout.Infinite);
    }
    public static async Task RunAsync()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "cache-crash-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var launch = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) launch.ArgumentList.Add(typeof(MobileCacheRegression).Assembly.Location);
        launch.ArgumentList.Add("--cache-crash-child"); launch.ArgumentList.Add(root);
        using var child = Process.Start(launch)!;
        try
        {
            for (var i = 0; i < 100 && !File.Exists(Path.Combine(root, "ready.txt")); i++) { if (child.HasExited) throw new Exception("Cache crash child exited before ready."); await Task.Delay(40); }
            var cache = await File.ReadAllTextAsync(Path.Combine(root, "ready.txt"));
            if (!Directory.EnumerateFiles(cache).Any()) throw new Exception("Crash fixture did not create an unsaved receive cache.");
            child.Kill(); await child.WaitForExitAsync();
            for (var i = 0; i < 100 && Directory.EnumerateFiles(cache).Any(); i++) await Task.Delay(20);
            if (Directory.EnumerateFiles(cache).Any()) throw new Exception("Delete-on-close cache survived process termination.");
            if (Directory.Exists(Path.Combine(root, "MobileChat"))) throw new Exception("Unsaved receive created a permanent download folder.");
        }
        finally { if (!child.HasExited) { child.Kill(); await child.WaitForExitAsync(); } }
    }
}
