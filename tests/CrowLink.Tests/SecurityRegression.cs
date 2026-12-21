using System.IO;
using System.Reflection;
using CrowLink.Protocol;
using CrowLink.Services;
using CrowLink.Services.Settings;

internal static class SecurityRegression
{
    public static async Task FileOwnershipAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "crowlink-security-" + Guid.NewGuid().ToString("N"));
        var settings = new SettingsService(Path.Combine(root, "settings.json"));
        settings.Current.ReceiveFolder = Path.Combine(root, "received");
        settings.Current.AutoApproveShare = false;
        await settings.SaveAsync();
        await using var host = await AppHost.CreateAsync(settingsPath: Path.Combine(root, "settings.json"));
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var batch = Guid.NewGuid();
        var file = Guid.NewGuid();
        var metadata = new FileMetadataMessage(batch, file, "verified.txt", 3, DateTimeOffset.UtcNow, false, true);
        await RejectAsync(() => InvokeAsync(host.Transfers, "HandleMetadataAsync", owner, metadata, CancellationToken.None));
        host.Transfers.ReceiveApprovalRequested += (_, _) => Task.FromResult(true);
        await InvokeAsync(host.Transfers, "HandleMetadataAsync", owner, metadata, CancellationToken.None);
        await RejectAsync(() => InvokeAsync(host.Transfers, "HandleChunkAsync", other, FileChunkMessage.CreatePayload(file, new byte[] { 1, 2, 3 }), CancellationToken.None));
        await RejectAsync(() => InvokeAsync(host.Transfers, "HandleCompleteAsync", other, new FileCompleteMessage(batch, file), CancellationToken.None));
        await RejectAsync(() => InvokeAsync(host.Transfers, "HandleCompleteAsync", owner, new FileCompleteMessage(Guid.NewGuid(), file), CancellationToken.None));
        await RejectAsync(() => InvokeAsync(host.Transfers, "HandleCancelAsync", other, new TransferCancelMessage(batch, "spoofed")));
        await RejectAsync(() => InvokeAsync(host.Transfers, "HandleCompleteAsync", owner, new FileCompleteMessage(batch, file, true), CancellationToken.None));
        await InvokeAsync(host.Transfers, "HandleChunkAsync", owner, FileChunkMessage.CreatePayload(file, new byte[] { 1, 2, 3 }), CancellationToken.None);
        await InvokeAsync(host.Transfers, "HandleCompleteAsync", owner, new FileCompleteMessage(batch, file), CancellationToken.None);
        await InvokeAsync(host.Transfers, "HandleCompleteAsync", owner, new FileCompleteMessage(batch, file, true), CancellationToken.None);
        if (!(await File.ReadAllBytesAsync(Path.Combine(settings.Current.ReceiveFolder, "verified.txt"))).SequenceEqual(new byte[] { 1, 2, 3 }))
            throw new Exception("Rejected cross-peer messages damaged the valid transfer.");
    }

    private static Task InvokeAsync(object target, string method, params object[] args) =>
        (Task)target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(target, args)!;

    private static async Task RejectAsync(Func<Task> action)
    {
        try { await action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Unsafe transfer message was accepted.");
    }
}
