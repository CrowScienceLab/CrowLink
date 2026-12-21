using System.Text;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using CrowLink.Services.Mobile;
using CrowLink.Services.Settings;

internal static class MobileChatRegression
{
    private static AppSettings TestSettings() => new() { ReceiveFolder = Path.Combine(AppContext.BaseDirectory, "chat-" + Guid.NewGuid().ToString("N")) };

    public static async Task SlowAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var chat = new MobileChatService(TestSettings()) { Now = () => now };
        var session = Guid.NewGuid();
        await chat.BeginAsync(session, _ => Task.CompletedTask);
        var id = Guid.NewGuid();
        string? state = null;
        chat.Changed += message => state = message.State;
        await chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatOffer", id, name = "slow.bin", size = 2 }), session);
        await chat.DecideAsync(id, true);
        for (int offset = 0; offset < 2; offset++)
        {
            now = now.AddMinutes(6);
            await chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatChunk", id, offset, data = "AQ==" }), session);
        }
        if (state != "완료") throw new Exception("Slow upload: " + state);
        var stale = Guid.NewGuid();
        await chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatOffer", id = stale, name = "late.bin", size = 1 }), session);
        now = now.AddMinutes(11);
        await chat.DecideAsync(stale, true);
        if (state != "시간 만료") throw new Exception("Stale offer accepted");
        await chat.EndAsync();
    }

    public static async Task QuotaAsync()
    {
        var chat = new MobileChatService(TestSettings());
        var session = Guid.NewGuid();
        await chat.BeginAsync(session, _ => Task.CompletedTask);
        for (int i = 0; i < 4; i++)
            await chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatOffer", id = Guid.NewGuid(), name = "big.png", kind = "image", size = MobileChatService.MaximumFileBytes }), session);
        try { await chat.SendTextAsync("ok"); }
        finally { await chat.EndAsync(); }
    }

    public static async Task PreserveAsync()
    {
        var chat = new MobileChatService(TestSettings());
        Directory.CreateDirectory(chat.DownloadFolder);
        var name = $".crowlink-receive-2147483647-{Guid.NewGuid():N}.partial";
        var saved = Path.Combine(chat.DownloadFolder, name);
        await File.WriteAllTextAsync(saved, "keep");
        var pending = Path.Combine(Directory.CreateDirectory(Path.Combine(chat.DownloadFolder, ".crowlink-staging")).FullName, name);
        await File.WriteAllTextAsync(pending, "unfinished");
        await chat.BeginAsync(Guid.NewGuid(), _ => Task.CompletedTask);
        await chat.EndAsync();
        if (File.Exists(pending)) throw new Exception("Stale staging file left behind");
        if (!File.Exists(saved)) throw new Exception("Saved file deleted");
    }

    public static async Task FragmentedPhotoAsync()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "chat-fragment-" + Guid.NewGuid().ToString("N"));
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        await using var log = new CrowLink.Services.Logging.LogService();
        await using var server = new MobileTouchpadService(new AppSettings { MobileTouchpadPort = port, ReceiveFolder = root }, log);
        server.PairingRequested += _ => Task.FromResult(true); await server.StartAsync();
        using var socket = new ClientWebSocket(); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), timeout.Token);
        async Task Send(object value) => await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value), WebSocketMessageType.Text, true, timeout.Token);
        async Task<JsonElement> Read(string type)
        {
            while (true)
            {
                using var data = new MemoryStream(); var buffer = new byte[8192]; WebSocketReceiveResult result;
                do { result = await socket.ReceiveAsync(buffer, timeout.Token); if (result.MessageType == WebSocketMessageType.Close) throw new Exception("Photo upload disconnected."); data.Write(buffer, 0, result.Count); } while (!result.EndOfMessage);
                var m = JsonSerializer.Deserialize<JsonElement>(data.ToArray()); if (m.GetProperty("type").GetString() == type) return m;
            }
        }
        await Send(new { type = "hello", code = server.PairingCode, name = "PHOTO TEST" }); var pair = await Read("paired");
        var session = pair.GetProperty("session").GetGuid(); var id = Guid.NewGuid();
        var photo = Enumerable.Range(0, 22001).Select(i => (byte)(i % 251)).ToArray();
        await Send(new { type = "chatOffer", id, session, name = "photo.jpg", size = photo.Length, kind = "file" });
        await Read("chatItem"); await server.Chat.DecideAsync(id, true); await Read("chatReady");
        var chunk = JsonSerializer.SerializeToUtf8Bytes(new { type = "chatChunk", id, session, offset = 0, data = Convert.ToBase64String(photo) });
        // Browser messages may be split into RFC6455 continuation frames independently of app chunks.
        await socket.SendAsync(chunk.AsMemory(0, 16384), WebSocketMessageType.Text, false, timeout.Token);
        await socket.SendAsync(chunk.AsMemory(16384), WebSocketMessageType.Text, true, timeout.Token);
        var completed = await Read("chatItem");
        if (completed.GetProperty("state").GetString() != "완료" || !server.HasActiveSession)
            throw new Exception("Fragmented photo upload ended the session.");
        Directory.CreateDirectory(root); var saved = Path.Combine(root, "photo-downloaded.jpg"); await server.Chat.SaveAsync(id, saved);
        if (!File.ReadAllBytes(saved).SequenceEqual(photo)) throw new Exception("Fragmented upload changed photo bytes.");
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token);
    }

    public static async Task ExplicitDisconnectAsync()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "chat-disconnect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        await using var log = new CrowLink.Services.Logging.LogService();
        await using var server = new MobileTouchpadService(new AppSettings { MobileTouchpadPort = port, ReceiveFolder = root }, log);
        server.PairingRequested += _ => Task.FromResult(true); await server.StartAsync();
        using var socket = new ClientWebSocket(); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), timeout.Token);
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { type = "hello", code = server.PairingCode, name = "CHAT TEST" }), WebSocketMessageType.Text, true, timeout.Token);
        await socket.ReceiveAsync(new byte[8192], timeout.Token);
        for (var i = 0; i < 50 && !server.Chat.Connected; i++) await Task.Delay(10, timeout.Token);
        if (!server.Chat.Connected) throw new Exception("Chat session was not established.");
        var source = Path.Combine(root, "locked.pdf"); await File.WriteAllBytesAsync(source, [1, 2, 3]);
        await server.Chat.OfferFileAsync(source);
        var id = Guid.NewGuid();
        await server.Chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatOffer", id, name = "partial.hwp", size = 100, kind = "file" }), server.Session!.SessionId);
        await server.Chat.DecideAsync(id, true);
        await server.DisconnectAsync();
        if (server.Chat.Connected || (Directory.Exists(server.Chat.CacheDirectory) && Directory.EnumerateFiles(server.Chat.CacheDirectory).Any()))
            throw new Exception("PC disconnect leaked chat permissions or partial files.");
        await File.WriteAllBytesAsync(source, [4]); // Pending source lock must also be released.
    }
    public static async Task NetworkAsync(MobileTouchpadService server, ClientWebSocket socket, CancellationToken token)
    {
        async Task Send(object value) => await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value), WebSocketMessageType.Text, true, token);
        async Task<JsonElement> Read(string type)
        {
            while (true)
            {
                using var data = new MemoryStream(); var buffer = new byte[8192]; WebSocketReceiveResult result;
                do { result = await socket.ReceiveAsync(buffer, token); data.Write(buffer, 0, result.Count); } while (!result.EndOfMessage);
                var message = JsonSerializer.Deserialize<JsonElement>(data.ToArray());
                if (message.GetProperty("type").GetString() == type) return message;
            }
        }
        var session = server.Session!.SessionId; var id = Guid.NewGuid();
        var bytes = Encoding.UTF8.GetBytes("%PDF-1.7\n실제 WebSocket 원본 전송\n");
        await Send(new { type = "chatOffer", id, session, name = "network.pdf", size = bytes.Length, kind = "file" });
        var offer = await Read("chatItem");
        if (offer.GetProperty("state").GetString() != "수락 대기") throw new Exception("Network file did not await acceptance.");
        await server.Chat.DecideAsync(id, true); await Read("chatReady");
        await Send(new { type = "chatChunk", id, session, offset = 0, data = Convert.ToBase64String(bytes) });
        var done = await Read("chatItem");
        if (done.GetProperty("state").GetString() != "완료") throw new Exception("Authenticated network upload did not complete.");
        await server.Chat.SendTextAsync("PC에서 휴대폰으로 한글"); var text = await Read("chatItem");
        if (text.GetProperty("text").GetString() != "PC에서 휴대폰으로 한글") throw new Exception("Network chat text changed.");
        await Send(new { type = "chatReceived", id = text.GetProperty("id").GetGuid(), session }); await Read("chatItem");
    }

    public static async Task RunAsync()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "chat-regression-" + Guid.NewGuid().ToString("N"));
        var chat = new MobileChatService(new AppSettings { ReceiveFolder = root });
        var session = Guid.NewGuid(); var wire = new List<JsonElement>(); var changes = new List<MobileChatMessage>();
        Directory.CreateDirectory(root);
        async Task<byte[]> Download(MobileChatMessage message, string name) { var file = Path.Combine(root, name); await chat.SaveAsync(message.Id, file); return await File.ReadAllBytesAsync(file); }
        bool CacheHasFiles() => Directory.Exists(chat.CacheDirectory) && Directory.EnumerateFiles(chat.CacheDirectory).Any();
        chat.Changed += changes.Add;
        await chat.BeginAsync(session, value => { wire.Add(JsonSerializer.SerializeToElement(value)); return Task.CompletedTask; });
        Task Receive(object value, Guid? owner = null) => chat.HandleAsync(JsonSerializer.SerializeToElement(value), owner ?? session);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        var incoming = Guid.NewGuid();
        var bytes = Enumerable.Range(0, 70001).Select(i => (byte)(i % 251)).ToArray();
        await Receive(new { type = "chatOffer", id = incoming, name = "자료.hwp", size = bytes.Length, kind = "file" });
        Check(!Directory.Exists(chat.DownloadFolder), "Offer must not upload file contents or create partial files.");
        Check(changes.Last().CanAccept, "Incoming file must await acceptance.");
        await chat.DecideAsync(incoming, true);
        Check(wire.Last().GetProperty("type").GetString() == "chatReady", "Accept must start sender-driven chunks.");
        await Receive(new { type = "chatChunk", id = incoming, offset = 0, data = Convert.ToBase64String(bytes[..MobileChatService.ChunkBytes]) });
        await Receive(new { type = "chatChunk", id = incoming, offset = MobileChatService.ChunkBytes, data = Convert.ToBase64String(bytes[MobileChatService.ChunkBytes..]) });
        var received = changes.Last();
        Check(received.State == "완료" && (await Download(received, "saved.hwp")).SequenceEqual(bytes), "Accepted arbitrary file must be byte-identical.");
        Check(received.LocalPath is not null && File.ReadAllBytes(received.LocalPath).SequenceEqual(bytes), "Acceptance must automatically save the completed file.");

        var unsafeName = Guid.NewGuid();
        await Receive(new { type = "chatOffer", id = unsafeName, name = "../outside.pdf", size = 1, kind = "file" });
        Check(wire.Last().GetProperty("type").GetString() == "chatError", "Traversal name was not rejected.");
        var unaccepted = Guid.NewGuid();
        await Receive(new { type = "chatOffer", id = unaccepted, name = "secret.zip", size = 1, kind = "file" });
        await Receive(new { type = "chatChunk", id = unaccepted, offset = 0, data = "AA==" });
        Check(changes.Last().State == "실패", "Unaccepted upload must not be written.");

        var stale = Guid.NewGuid(); var before = changes.Count;
        await Receive(new { type = "chatText", id = stale, text = "wrong owner" }, Guid.NewGuid());
        Check(changes.Count == before, "Stale session must not write chat contents.");
        var textId = Guid.NewGuid();
        await Receive(new { type = "chatText", id = textId, text = "한글 <script>그대로 텍스트</script>" });
        Check(changes.Last().LocalPath is null, "Text must stay in memory until download.");
        Check(!changes.Last().CanDownload && changes.Last().CanCopy, "Text must support copy only.");
        try { await chat.SaveAsync(textId, Path.Combine(root, "forbidden.txt")); throw new Exception("Text saving was allowed."); } catch (IOException) { }
        Check(!File.Exists(Path.Combine(root, "forbidden.txt")), "Text created a file.");

        var corruptImage = Guid.NewGuid();
        await Receive(new { type = "chatOffer", id = corruptImage, name = "decode-fails.png", size = 3, kind = "image" });
        Check(changes.Last().CanAccept, "Photos must also await acceptance.");
        await chat.DecideAsync(corruptImage, true);
        await Receive(new { type = "chatChunk", id = corruptImage, offset = 0, data = "AQID" });
        Check(changes.Last().State == "완료" && (await Download(changes.Last(), "saved.png")).SequenceEqual(new byte[] { 1, 2, 3 }), "Image decoding must not block raw transfer.");

        Directory.CreateDirectory(root); var outboundPath = Path.Combine(root, "PC.pdf"); await File.WriteAllBytesAsync(outboundPath, bytes);
        wire.Clear(); await chat.OfferFileAsync(outboundPath); var outbound = changes.Last().Id;
        Check(wire.Count == 1 && wire[0].GetProperty("type").GetString() == "chatItem", "Outbound offer leaked payload before acceptance.");
        await Receive(new { type = "chatAccept", id = outbound });
        var assembled = new List<byte>();
        while (wire.Last().GetProperty("type").GetString() == "chatChunk")
        {
            var data = Convert.FromBase64String(wire.Last().GetProperty("data").GetString()!); assembled.AddRange(data);
            await Receive(new { type = "chatPull", id = outbound, offset = assembled.Count });
        }
        Check(wire.Last().GetProperty("type").GetString() == "chatEnd" && assembled.SequenceEqual(bytes), "Download chunks differ from original.");
        Check(changes.Last().State == "전송 중", "Sender must await receiver completion acknowledgement.");
        await Receive(new { type = "chatReceived", id = outbound }); Check(changes.Last().State == "완료", "Completion acknowledgement ignored.");

        var cancelled = Guid.NewGuid();
        await Receive(new { type = "chatOffer", id = cancelled, name = "cancel.zip", size = 2, kind = "file" });
        await chat.DecideAsync(cancelled, true); await Receive(new { type = "chatChunk", id = cancelled, offset = 0, data = "AA==" });
        await chat.CancelAsync(cancelled);
        Check(!Directory.EnumerateFiles(chat.CacheDirectory, "*cancel.zip.partial").Any(), "Cancelled upload left data behind.");
        var disconnect = Guid.NewGuid();
        await Receive(new { type = "chatOffer", id = disconnect, name = "disconnect.pdf", size = 2, kind = "file" });
        await chat.DecideAsync(disconnect, true); await chat.EndAsync();
        Check(changes.Last().State == "연결 종료 · 만료" && !CacheHasFiles(), "Disconnect must invalidate offers and clean all temporary files.");
        Check(File.Exists(Path.Combine(root, "saved.hwp")) && File.Exists(received.LocalPath), "Accepted completed files must survive disconnect.");
        var nextSession = Guid.NewGuid(); await chat.BeginAsync(nextSession, _ => Task.CompletedTask);
        if (await chat.BeginAsync(session, _ => Task.CompletedTask, () => false)) throw new Exception("Stale session replaced the new chat.");
        await chat.EndAsync(session); Check(chat.Connected, "Stale teardown ended the new chat."); await chat.EndAsync(nextSession);
    }
}
