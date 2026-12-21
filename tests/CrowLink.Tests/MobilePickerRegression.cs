using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using CrowLink.Services.Logging;
using CrowLink.Services.Mobile;
using CrowLink.Services.Settings;

internal static class MobilePickerRegression
{
    private static async Task<JsonElement> Read(ClientWebSocket socket, string type, CancellationToken token, List<JsonElement>? seen = null)
    {
        while (true)
        {
            using var data = new MemoryStream(); var buffer = new byte[8192]; WebSocketReceiveResult result;
            do { result = await socket.ReceiveAsync(buffer, token); if (result.MessageType == WebSocketMessageType.Close) throw new Exception("Unexpected mobile disconnect"); data.Write(buffer, 0, result.Count); } while (!result.EndOfMessage);
            var m = JsonSerializer.Deserialize<JsonElement>(data.ToArray()); seen?.Add(m);
            if (m.GetProperty("type").GetString() == type) return m;
        }
    }
    private static async Task Send(ClientWebSocket socket, object value, CancellationToken token) => await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value), WebSocketMessageType.Text, true, token);
    public static async Task RunAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)); var token = timeout.Token;
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        await using var log = new LogService(); await using var server = new MobileTouchpadService(new AppSettings { MobileTouchpadPort = port }, log);
        var approvals = 0; server.PairingRequested += _ => { approvals++; return Task.FromResult(true); }; await server.StartAsync();
        async Task<ClientWebSocket> Open() { var s = new ClientWebSocket(); await s.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), token); return s; }
        using var first = await Open(); await Send(first, new { type = "hello", code = server.PairingCode, name = "PICKER TEST" }, token); var pair = await Read(first, "paired", token);
        var session = pair.GetProperty("session").GetGuid(); var credential = pair.GetProperty("resumeToken").GetString()!;
        if (credential.Length < 32) throw new Exception("Resume credential lacks entropy.");
        await Send(first, new { type = "chatText", session, id = Guid.NewGuid(), text = "첨부 전 대화" }, token); await Read(first, "chatItem", token);
        await Send(first, new { type = "pickerBegin", session }, token); await Read(first, "pickerReady", token); first.Abort();
        await Task.Delay(5500, token);
        if (!server.IsRunning || !server.HasActiveSession) throw new Exception("Picker exit longer than five seconds ended the approved session.");
        using (var bad = await Open()) { await Send(bad, new { type = "resume", session, token = "invalid" }, token); await Read(bad, "resumeDenied", token); }
        using var resumed = await Open(); await Send(resumed, new { type = "resume", session, token = credential }, token); var replay = new List<JsonElement>(); var response = await Read(resumed, "resumed", token, replay);
        if (response.GetProperty("session").GetGuid() != session || approvals != 1 || !server.Chat.Connected || !replay.Any(m => m.TryGetProperty("text", out var t) && t.GetString() == "첨부 전 대화")) throw new Exception("Picker resume lost identity, approval, or chat.");
        await Send(resumed, new { type = "pickerEnd", session }, token); await Read(resumed, "pickerEnded", token);
        await Send(resumed, new { type = "chatText", session, id = Guid.NewGuid(), text = "복귀 후 전송" }, token); await Read(resumed, "chatItem", token);
        await Send(resumed, new { type = "pickerBegin", session }, token); await Read(resumed, "pickerReady", token); await server.DisconnectAsync();
        using var revoked = await Open(); await Send(revoked, new { type = "resume", session, token = credential }, token); await Read(revoked, "resumeDenied", token);
        if (server.HasActiveSession || server.Chat.Connected) throw new Exception("PC stop did not revoke picker recovery.");

        server.PickerGracePeriod = TimeSpan.FromMilliseconds(120);
        using var expiring = await Open(); await Send(expiring, new { type = "hello", code = server.PairingCode, name = "EXPIRY" }, token); var expiryPair = await Read(expiring, "paired", token); var expiryId = expiryPair.GetProperty("session").GetGuid();
        await Send(expiring, new { type = "pickerBegin", session = expiryId }, token); await Read(expiring, "pickerReady", token); expiring.Abort(); await Task.Delay(300, token);
        if (server.HasActiveSession || server.Chat.Connected) throw new Exception("Picker grace timeout did not revoke session.");
        server.BackgroundGracePeriod = TimeSpan.FromMilliseconds(100);
        using var hidden = await Open(); await Send(hidden, new { type = "hello", code = server.PairingCode, name = "BACKGROUND" }, token); var hiddenPair = await Read(hidden, "paired", token); var hiddenId = hiddenPair.GetProperty("session").GetGuid();
        await Send(hidden, new { type = "visibility", session = hiddenId, active = false }, token);
        await Send(hidden, new { type = "visibility", session = hiddenId, active = true }, token);
        await Send(hidden, new { type = "chatText", session = hiddenId, id = Guid.NewGuid(), text = "빠른 복귀" }, token); await Read(hidden, "chatItem", token);
        await Task.Delay(200, token); if (!server.HasActiveSession) throw new Exception("Cancelled background timer ended a returned session.");
        await Send(hidden, new { type = "visibility", session = hiddenId, active = false }, token); await Task.Delay(300, token);
        if (server.HasActiveSession) throw new Exception("Ordinary background exit must still disconnect.");
    }
}
