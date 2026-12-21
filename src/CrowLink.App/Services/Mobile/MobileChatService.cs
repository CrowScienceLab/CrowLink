using System.Text;
using System.Text.Json;
using CrowLink.Services.Settings;
using CrowLink.Utilities;

namespace CrowLink.Services.Mobile;

public sealed record MobileChatMessage(Guid Id, string Kind, string Name, string Text, long Size,
    bool Incoming, string State, long Bytes = 0, string? LocalPath = null, string Mime = "application/octet-stream", byte[]? ImageData = null)
{
    public bool CanAccept => Incoming && State == "수락 대기";
    public bool IsText => Kind == "text";
    public bool CanCopy => State == "완료" && Kind is "text" or "image";
    public bool CanDownload => State == "완료" && !IsText && LocalPath is not null;
    public bool HasProgress => Size > 0 && State != "완료";
    public string Progress => $"{Bytes:N0} / {Size:N0} bytes";
    public bool CanCancel => State is "수락 대기" or "전송 중" or "전달 중";
    public string Heading => $"{(Incoming ? "휴대폰 → PC" : "PC → 휴대폰")} · {Name}";
    public string Detail => $"{State}{(Size > 0 ? $" · {Bytes:N0} / {Size:N0} bytes" : "")}";
}

// One authenticated connection owns every offer. Payloads travel only after acceptance,
// one acknowledged chunk at a time; a disconnect invalidates all pending offers.
public sealed class MobileChatService(AppSettings settings)
{
    public const long MaximumFileBytes = 64 * 1024 * 1024;
    public const int ChunkBytes = 48 * 1024;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, Entry> _entries = [];
    private Func<object, Task>? _send;
    private Guid _session;
    internal Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;
    private long _reserved;
    private readonly string _cacheRoot = Path.Combine(Path.GetTempPath(), "CrowLinkChat", Guid.NewGuid().ToString("N"));
    internal string CacheDirectory => _cacheRoot;
    public event Action<MobileChatMessage>? Changed;
    public event Action? Reset;
    public string DownloadFolder => Path.Combine(settings.ReceiveFolder, "MobileChat");
    public bool Connected => _send is not null;
    private sealed class Entry(MobileChatMessage message)
    {
        public MobileChatMessage Message = message;
        public FileStream? Stream;
        public FileStream? CacheOwner;
        public string? Partial;
        public long Acknowledged;
        public long LastReport;
        public DateTimeOffset LastActivity;
    }

    public async Task<bool> BeginAsync(Guid session, Func<object, Task> send, Func<bool>? isCurrent = null)
    {
        await _gate.WaitAsync();
        try { if (isCurrent is not null && !isCurrent()) return false; Clear(); CleanupAbandonedSaves(); _session = session; _send = send; Reset?.Invoke(); return true; }
        finally { _gate.Release(); }
    }
    public async Task EndAsync(Guid? expectedSession = null)
    {
        await _gate.WaitAsync();
        try
        {
            if (expectedSession is { } expected && expected != _session) return;
            _send = null; _session = Guid.Empty;
            foreach (var entry in _entries.Values)
                if (entry.Message.CanCancel) { Close(entry); Set(entry, entry.Message with { State = "연결 종료 · 만료" }); }
            Clear(); Reset?.Invoke();
        }
        finally { _gate.Release(); }
    }
    private void Clear() { foreach (var e in _entries.Values) Close(e); _entries.Clear(); _reserved = 0; try { if (Directory.Exists(_cacheRoot)) Directory.Delete(_cacheRoot); } catch (IOException) { } }
    private static void Close(Entry e)
    {
        e.Stream?.Dispose(); e.Stream = null;
        e.CacheOwner?.Dispose(); e.CacheOwner = null;
        if (e.Partial is { } path) { try { File.Delete(path); } catch (IOException) { } e.Partial = null; }
    }
    private void EnsureConnected() { if (_send is null) throw new IOException("먼저 휴대폰을 연결하세요."); }
    private void Reserve(Guid id, long size)
    {
        EnsureConnected();
        if (id == Guid.Empty || _entries.ContainsKey(id)) throw new InvalidDataException("중복 메시지입니다.");
        if (_entries.Count >= 200 || _entries.Values.Count(e => e.Message.CanCancel) >= 16)
            throw new InvalidDataException("대화/대기 한도에 도달했습니다. 전송을 마친 뒤 다시 연결하세요.");
        if (size < 0 || size > MaximumFileBytes || _reserved + size > 256 * 1024 * 1024)
            throw new InvalidDataException("파일은 64MB, 연결당 합계는 256MB까지입니다.");
        _reserved += size;
    }
    private static string SafeName(string name)
    {
        if (name.Length is < 1 or > 180 || name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.EndsWith(' '))
            throw new InvalidDataException("파일 이름을 확인하세요.");
        return name;
    }
    private static string ImageMime(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp", _ => "application/octet-stream" };
    private Task AddAsync(Entry entry)
    {
        entry.LastActivity = Now();
        _entries.Add(entry.Message.Id, entry);
        return Publish(entry);
    }
    private void Set(Entry entry, MobileChatMessage message)
    {
        var notify = entry.Message.State != message.State || entry.Message.LocalPath != message.LocalPath || Environment.TickCount64 - entry.LastReport >= 150;
        if (entry.Message.State != message.State || message.Bytes > entry.Message.Bytes)
            entry.LastActivity = Now();
        entry.Message = message;
        if (notify) { entry.LastReport = Environment.TickCount64; Changed?.Invoke(message); }
    }
    private Task Emit(object value) => _send?.Invoke(value) ?? throw new IOException("휴대폰 연결이 종료됐습니다.");
    private async Task Publish(Entry e)
    {
        Changed?.Invoke(e.Message);
        var m = e.Message;
        await Emit(new { type = "chatItem", id = m.Id, kind = m.Kind, name = m.Name, text = m.Text,
            size = m.Size, from = m.Incoming ? "phone" : "pc", state = m.State, bytes = m.Bytes, mime = m.Mime });
    }
    private string NewPath(Guid id, string name) => PathSecurity.GetSafeDestination(_cacheRoot, $"{id:N}-{name}");

    public async Task SendTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text.Length > 100000) throw new InvalidDataException("텍스트는 100,000자까지입니다.");
        await _gate.WaitAsync();
        try
        {
            var id = Guid.NewGuid(); Reserve(id, Encoding.UTF8.GetByteCount(text));
            var e = new Entry(new(id, "text", "텍스트", text, 0, false, "전달 중"));
            await AddAsync(e);
        }
        finally { _gate.Release(); }
    }
    public async Task OfferFileAsync(string path, bool image = false)
    {
        await _gate.WaitAsync();
        FileStream? opened = null;
        try
        {
            var name = SafeName(Path.GetFileName(path));
            opened = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, ChunkBytes, true);
            if (image && opened.Length > 12 * 1024 * 1024) throw new InvalidDataException("채팅 이미지는 12MB까지입니다. 파일로 첨부하세요.");
            var id = Guid.NewGuid(); Reserve(id, opened.Length);
            var mime = image ? ImageMime(name) : "application/octet-stream";
            var e = new Entry(new(id, image ? "image" : "file", name, "", opened.Length, false,
                "수락 대기", LocalPath: Path.GetFullPath(path), Mime: mime,
                ImageData: image ? await File.ReadAllBytesAsync(path) : null)) { Stream = opened };
            opened = null; await AddAsync(e);
        }
        finally { opened?.Dispose(); _gate.Release(); }
    }
    public async Task OfferImageAsync(byte[] image)
    {
        if (image.Length > 12 * 1024 * 1024) throw new InvalidDataException("채팅 이미지는 12MB까지입니다.");
        await _gate.WaitAsync();
        FileStream? cache = null;
        try
        {
            var id = Guid.NewGuid(); Reserve(id, image.Length); Directory.CreateDirectory(_cacheRoot);
            var path = NewPath(id, "붙여넣은이미지.png");
            cache = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, ChunkBytes, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            await cache.WriteAsync(image); cache.Position = 0;
            var e = new Entry(new(id, "image", "붙여넣은이미지.png", "", image.Length, false, "수락 대기", LocalPath: path, Mime: "image/png", ImageData: image)) { Stream = cache, CacheOwner = cache };
            cache = null; await AddAsync(e);
        }
        finally { cache?.Dispose(); _gate.Release(); }
    }
    public async Task SaveAsync(Guid id, string destination)
    {
        await _gate.WaitAsync();
        try
        {
            if (!_entries.TryGetValue(id, out var e) || !e.Message.CanDownload) throw new IOException("만료된 자료입니다.");
            var full = Path.GetFullPath(destination);
            if (full.StartsWith(_cacheRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("임시 폴더에 보관할 수 없습니다.");
            if (e.CacheOwner is { } cache)
            {
                var position = cache.Position;
                try { cache.Position = 0; await using var output = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None, ChunkBytes, true); await cache.CopyToAsync(output); }
                finally { cache.Position = position; }
            }
            else if (!full.Equals(e.Message.LocalPath, StringComparison.OrdinalIgnoreCase)) File.Copy(e.Message.LocalPath!, full, true);
        }
        finally { _gate.Release(); }
    }
    public async Task SuspendAsync(Guid session)
    {
        await _gate.WaitAsync();
        try { if (_session != session) return; _send = null; foreach (var e in _entries.Values) if (e.Message.State is "전송 중" or "전달 중") { Close(e); Set(e, e.Message with { State = "중단 · 다시 전송", LocalPath = null, ImageData = null }); } }
        finally { _gate.Release(); }
    }
    public async Task<bool> ReattachAsync(Guid session, Func<object, Task> send, Func<bool> isCurrent)
    {
        await _gate.WaitAsync();
        try { if (_session != session || !isCurrent()) return false; _send = send; foreach (var e in _entries.Values) await Publish(e); return true; }
        finally { _gate.Release(); }
    }
    public async Task DecideAsync(Guid id, bool accept)
    {
        await _gate.WaitAsync();
        try
        {
            EnsureConnected();
            if (!_entries.TryGetValue(id, out var e) || !e.Message.CanAccept) return;
            if (Now() - e.LastActivity > TimeSpan.FromMinutes(10))
            { Close(e); Set(e, e.Message with { State = "시간 만료" }); await Publish(e); return; }
            if (accept) await Accept(e);
            else { Close(e); Set(e, e.Message with { State = "거절" }); await Publish(e); }
        }
        finally { _gate.Release(); }
    }
    public async Task CancelAsync(Guid id)
    {
        await _gate.WaitAsync();
        try
        {
            if (!_entries.TryGetValue(id, out var e) || !e.Message.CanCancel) return;
            Close(e); Set(e, e.Message with { State = "취소" }); if (Connected) await Publish(e);
        }
        finally { _gate.Release(); }
    }
    private async Task Accept(Entry e)
    {
        Directory.CreateDirectory(_cacheRoot);
        var path = NewPath(e.Message.Id, e.Message.Name);
        e.Partial = path + ".partial";
        e.Stream = new FileStream(e.Partial, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, ChunkBytes, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        Set(e, e.Message with { State = "전송 중" }); await Publish(e);
        if (e.Message.Size == 0) await FinishIncoming(e);
        else await Emit(new { type = "chatReady", id = e.Message.Id, offset = 0 });
    }
    private async Task FinishIncoming(Entry e)
    {
        await e.Stream!.FlushAsync();
        byte[]? preview = null;
        if (e.Message.Kind == "image") { e.Stream.Position = 0; preview = new byte[(int)e.Message.Size]; await e.Stream.ReadExactlyAsync(preview); }
        e.CacheOwner = e.Stream; e.Stream = null;
        Directory.CreateDirectory(DownloadFolder);
        Directory.CreateDirectory(StagingFolder);
        var target = PathSecurity.GetAvailablePath(PathSecurity.GetSafeDestination(DownloadFolder, e.Message.Name));
        var pending = PathSecurity.GetSafeDestination(StagingFolder, $".crowlink-receive-{Environment.ProcessId}-{Guid.NewGuid():N}.partial");
        try
        {
            e.CacheOwner.Position = 0;
            await using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, ChunkBytes, FileOptions.Asynchronous))
            { await e.CacheOwner.CopyToAsync(output); await output.FlushAsync(); }
            File.Move(pending, target);
        }
        finally { if (File.Exists(pending)) File.Delete(pending); }
        var path = target;
        Close(e);
        Set(e, e.Message with { State = "완료", LocalPath = path, ImageData = preview }); await Publish(e);
    }
    private string StagingFolder => Path.Combine(DownloadFolder, ".crowlink-staging");

    private void CleanupAbandonedSaves()
    {
        try { CleanupStagingFolder(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            // An inaccessible staging directory must not block pairing or text chat.
        }
    }

    private void CleanupStagingFolder()
    {
        if (!Directory.Exists(StagingFolder) || File.GetAttributes(StagingFolder).HasFlag(FileAttributes.ReparsePoint)) return;
        foreach (var pending in Directory.EnumerateFiles(StagingFolder, ".crowlink-receive-*.partial"))
        {
            var match = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(pending), "^\\.crowlink-receive-([0-9]+)-[a-f0-9]{32}\\.partial$");
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out var pid)) continue;
            try { using var process = System.Diagnostics.Process.GetProcessById(pid); if (!process.HasExited) continue; }
            catch (ArgumentException) { }
            try { File.Delete(PathSecurity.GetSafeDestination(StagingFolder, Path.GetFileName(pending))); }
            catch (IOException) { }
        }
    }
    private async Task SendNext(Entry e)
    {
        if (e.Stream is null) return;
        if (e.Stream.Position == e.Message.Size)
        {
            if (!ReferenceEquals(e.Stream, e.CacheOwner)) e.Stream.Dispose(); e.Stream = null;
            await Emit(new { type = "chatEnd", id = e.Message.Id }); return;
        }
        var offset = e.Stream.Position;
        var data = new byte[(int)Math.Min(ChunkBytes, e.Message.Size - offset)];
        await e.Stream.ReadExactlyAsync(data);
        await Emit(new { type = "chatChunk", id = e.Message.Id, offset, data = Convert.ToBase64String(data) });
    }

    public async Task HandleAsync(JsonElement root, Guid session)
    {
        await _gate.WaitAsync();
        Guid id = default;
        try
        {
            EnsureConnected();
            if (session != _session || !Guid.TryParse(root.GetProperty("id").GetString(), out id)) return;
            var type = root.GetProperty("type").GetString();
            if (type is "chatText" or "chatOffer")
            {
                if (type == "chatText")
                {
                    var text = root.GetProperty("text").GetString() ?? "";
                    if (text.Length is < 1 or > 100000) throw new InvalidDataException("텍스트는 1~100,000자까지입니다.");
                    Reserve(id, Encoding.UTF8.GetByteCount(text));
                    var e = new Entry(new(id, "text", "텍스트", text, 0, true, "완료"));
                    await AddAsync(e);
                }
                else
                {
                    var name = SafeName(root.GetProperty("name").GetString() ?? "");
                    var size = root.GetProperty("size").GetInt64();
                    var image = root.TryGetProperty("kind", out var kind) && kind.GetString() == "image";
                    if (image && size > 12 * 1024 * 1024) throw new InvalidDataException("채팅 이미지는 12MB까지입니다. 파일로 첨부하세요.");
                    Reserve(id, size);
                    var e = new Entry(new(id, image ? "image" : "file", name, "", size, true, "수락 대기", Mime: image ? ImageMime(name) : "application/octet-stream"));
                    await AddAsync(e);
                }
                return;
            }
            if (!_entries.TryGetValue(id, out var entry)) throw new InvalidDataException("만료되거나 알 수 없는 첨부입니다.");
            var m = entry.Message;
            if (m.CanCancel && Now() - entry.LastActivity > TimeSpan.FromMinutes(10))
            { Close(entry); Set(entry, m with { State = "시간 만료" }); await Publish(entry); return; }
            if ((type == "chatCancel" && m.CanCancel) || (type == "chatReject" && !m.Incoming && m.State == "수락 대기"))
            { Close(entry); Set(entry, m with { State = type == "chatReject" ? "거절" : "취소" }); await Publish(entry); }
            else if (type == "chatAccept" && !m.Incoming && m.State == "수락 대기")
            { Set(entry, m with { State = "전송 중" }); await Publish(entry); await SendNext(entry); }
            else if (type == "chatReceived" && !m.Incoming && (m.State == "전달 중" || (m.State == "전송 중" && entry.Stream is null && entry.Acknowledged == m.Size)))
            { Set(entry, m with { State = "완료", Bytes = m.Size }); await Publish(entry); }
            else if (type == "chatPull" && !m.Incoming && m.State == "전송 중" && entry.Stream is not null)
            {
                var offset = root.GetProperty("offset").GetInt64();
                if (offset != entry.Stream.Position || offset <= entry.Acknowledged) throw new InvalidDataException("첨부 응답 순서가 맞지 않습니다.");
                entry.Acknowledged = offset; Set(entry, m with { Bytes = offset }); await SendNext(entry);
            }
            else if (type == "chatChunk" && m.Incoming)
            {
                if (m.State != "전송 중" || entry.Stream is null) throw new InvalidDataException("수락하지 않은 파일 데이터입니다.");
                var offset = root.GetProperty("offset").GetInt64();
                var encoded = root.GetProperty("data").GetString() ?? "";
                if (encoded.Length > ChunkBytes * 4 / 3 + 4) throw new InvalidDataException("전송 조각이 너무 큽니다.");
                var data = Convert.FromBase64String(encoded);
                if (data.Length is 0 or > ChunkBytes || offset != entry.Stream.Position || offset + data.Length > m.Size)
                    throw new InvalidDataException("파일 크기 또는 순서가 맞지 않습니다.");
                await entry.Stream.WriteAsync(data); Set(entry, m with { Bytes = offset + data.Length });
                if (entry.Stream.Position == m.Size) await FinishIncoming(entry);
                else await Emit(new { type = "chatReady", id, offset = entry.Stream.Position });
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            if (id != Guid.Empty && _entries.TryGetValue(id, out var e) && e.Message.CanCancel)
            { Close(e); Set(e, e.Message with { State = "실패" }); await Publish(e); }
            if (Connected) await Emit(new { type = "chatError", id, message = ex.Message });
        }
        finally { _gate.Release(); }
    }
}
