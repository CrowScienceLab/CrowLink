using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CrowLink.Services.Mobile;

public sealed partial class MobileTouchpadService
{
    private string _resumeToken = "";
    private DateTimeOffset _pickerUntil = DateTimeOffset.MinValue;
    private CancellationTokenSource? _pickerTimer, _backgroundTimer;
    internal TimeSpan PickerGracePeriod { get; set; } = TimeSpan.FromMinutes(5);
    internal TimeSpan BackgroundGracePeriod { get; set; } = TimeSpan.FromSeconds(5);
    private void CancelLifecycleTimers()
    {
        _pickerTimer?.Cancel(); _pickerTimer?.Dispose(); _pickerTimer = null;
        _backgroundTimer?.Cancel(); _backgroundTimer?.Dispose(); _backgroundTimer = null;
    }
    private static bool IsResumeRequest(string? message)
    {
        if (message is null) return false;
        using var json = JsonDocument.Parse(message);
        return json.RootElement.TryGetProperty("type", out var type) && type.GetString() == "resume";
    }
    private async Task ReceiveMobileLoopAsync(MobileWebSocket socket, MobileSessionSnapshot session, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var text = await socket.ReceiveTextAsync(token, MobileContentLimits.MessageBytes);
            if (text is null || !await ProcessInputAsync(text, session, socket, token)) break;
        }
    }
    private async Task HandleResumeAsync(IDisposable client, MobileWebSocket socket, string message, CancellationToken token)
    {
        using var json = JsonDocument.Parse(message); var root = json.RootElement;
        MobileSessionSnapshot? session = null; IDisposable? oldClient = null;
        lock (_stateGate)
        {
            if (_session is { } current && _pickerUntil > DateTimeOffset.UtcNow &&
                TryGetGuid(root, "session", out var id) && id == current.SessionId &&
                _resumeToken.Length >= 32 && TryGetString(root, "token", out var supplied) && supplied.Length == _resumeToken.Length &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(_resumeToken)))
            { session = current; oldClient = _activeClient; _activeClient = client; _activeSocket = socket; }
        }
        if (session is null) { await SendAsync(socket, new { type = "resumeDenied", message = "첨부 복귀 시간이 만료되었거나 PC에서 연결을 종료했습니다." }, token); return; }
        oldClient?.Dispose();
        try
        {
            await Chat.SuspendAsync(session.SessionId);
            if (!await Chat.ReattachAsync(session.SessionId, payload => SendAsync(socket, payload, token),
                () => Session?.SessionId == session.SessionId && ReferenceEquals(_activeClient, client))) return;
            await SendAsync(socket, new { type = "resumed", session = session.SessionId, resumeToken = _resumeToken }, token);
            SetStatus("첨부 선택 연결 복구됨 · 복귀 확인 대기");
            await ReceiveMobileLoopAsync(socket, session, token);
        }
        finally { await CompleteMobileSocketAsync(client, session, token); }
    }
    private async Task CompleteMobileSocketAsync(IDisposable client, MobileSessionSnapshot session, CancellationToken token)
    {
        var owns = false; var preserve = false; var reconnectPan = false;
        lock (_stateGate)
        {
            if (_session?.SessionId == session.SessionId && ReferenceEquals(_activeClient, client))
            {
                owns = true; _activeClient = null; _activeSocket = null;
                var stopped = _phoneStopRequest == session.SessionId;
                _phoneStopRequest = null;
                preserve = !stopped && !token.IsCancellationRequested && _pickerUntil > DateTimeOffset.UtcNow;
                reconnectPan = UsePan && !stopped && !token.IsCancellationRequested;
                if (!preserve) { _session = null; _resumeToken = ""; CancelLifecycleTimers(); }
            }
        }
        if (!owns) return;
        client.Dispose(); // Release any concurrent socket writer before waiting for chat cleanup.
        ReleaseButtons();
        if (preserve) { await Chat.SuspendAsync(session.SessionId); SetStatus("사진/파일 선택 중 · 최대 5분 복귀 대기 · 입력 제어 중지"); return; }
        await Chat.EndAsync(session.SessionId);
        if (reconnectPan)
        {
            RefreshAddresses();
            SetStatus("휴대폰 연결 끊김 · PAN 재연결 및 인증 대기");
            _ = CheckClosedBrowserAsync(token);
            return;
        }
        SetStatus("휴대폰 연결 종료 · 임시 자료 정리됨");
        QueueAutoStop();
    }
    private async Task HandleLifecycleAsync(string type, JsonElement root, MobileSessionSnapshot session, MobileWebSocket socket, CancellationToken token)
    {
        var delay = TimeSpan.Zero; CancellationToken timerToken = default;
        lock (_stateGate)
        {
            if (_session?.SessionId != session.SessionId || !ReferenceEquals(_activeSocket, socket)) return;
            if (type == "pickerBegin")
            {
                CancelLifecycleTimers(); _pickerUntil = DateTimeOffset.UtcNow + PickerGracePeriod;
                _pickerTimer = CancellationTokenSource.CreateLinkedTokenSource(token); timerToken = _pickerTimer.Token; delay = PickerGracePeriod;
            }
            else if (type == "pickerEnd") { CancelLifecycleTimers(); _pickerUntil = DateTimeOffset.MinValue; }
            else if (TryGetBoolean(root, "active", out var active))
            {
                _backgroundTimer?.Cancel(); _backgroundTimer?.Dispose(); _backgroundTimer = null;
                if (!active && _pickerUntil <= DateTimeOffset.UtcNow) { _backgroundTimer = CancellationTokenSource.CreateLinkedTokenSource(token); timerToken = _backgroundTimer.Token; delay = BackgroundGracePeriod; }
            }
        }
        if (type == "pickerBegin") { ReleaseButtons(); await SendAsync(socket, new { type = "pickerReady", expiresMs = (int)PickerGracePeriod.TotalMilliseconds }, token); }
        else if (type == "pickerEnd") { SetStatus($"{session.DeviceName} 연결됨"); await SendAsync(socket, new { type = "pickerEnded" }, token); }
        if (delay > TimeSpan.Zero) _ = ExpireLifecycleAsync(session.SessionId, delay, timerToken);
    }
    private async Task ExpireLifecycleAsync(Guid id, TimeSpan delay, CancellationToken token)
    {
        try { await Task.Delay(delay, token); await DisconnectAsync("화면 이탈/첨부 복귀 시간 만료 · 임시 자료 정리됨", CancellationToken.None, id, token); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { await _log.ErrorAsync("Mobile lifecycle cleanup", ex); }
    }
}
