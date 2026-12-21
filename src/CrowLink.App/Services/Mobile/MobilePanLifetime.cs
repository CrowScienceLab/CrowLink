using System.Net;

namespace CrowLink.Services.Mobile;

public sealed partial class MobileTouchpadService
{
    private IPAddress? _managedPan;
    private DateTimeOffset _awaitPanUntil;
    private readonly SemaphoreSlim _stopGate = new(1, 1);
    internal Func<CancellationToken, Task<PanResult>> LeavePan { get; init; } =
        token => WindowsPanConnection.RequestAsync(PanAction.Disconnect, token);

    // Explicit user action may also release a PAN joined outside CrowLink.
    internal async Task DisconnectPanAsync()
    {
        lock (_stateGate)
        {
            if (!UsePan || !IsRunning || MobileAddress.Select(_addresses, true) is not { } current) return;
            _managedPan = current;
        }
        await StopAsync().ConfigureAwait(false);
    }

    internal void PanJoinRequested()
    {
        lock (_stateGate)
        {
            if (!IsRunning || !UsePan) return;
            _managedPan = MobileAddress.Select(_addresses, true);
            _awaitPanUntil = _managedPan is null ? DateTimeOffset.UtcNow.AddSeconds(30) : default;
        }
    }

    private async Task<bool> ReleasePanAsync()
    {
        IPAddress? owned;
        lock (_stateGate)
        {
            owned = _managedPan;
            _managedPan = null;
            _awaitPanUntil = default;
        }
        if (owned == null || !owned.Equals(MobileAddress.Select(ReadAddresses(), true))) return true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var result = await LeavePan(timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
            if (result != PanResult.Requested) return false;
            for (var i = 0; i < 12; i++)
            {
                await Task.Delay(250, timeout.Token).ConfigureAwait(false);
                if (!owned.Equals(MobileAddress.Select(ReadAddresses(), true))) return true;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { await _log.WarningAsync($"PAN release failed: {ex.GetType().Name}").ConfigureAwait(false); }
        return false;
    }

    // A closed browser and a dropped radio both end the socket. Give the OS
    // time to report a lost PAN before deciding whether to stop or reconnect.
    internal TimeSpan PanCloseGrace { get; init; } = TimeSpan.FromSeconds(5);
    internal async Task CheckClosedBrowserAsync(CancellationToken token)
    {
        IPAddress? previous;
        lock (_stateGate) previous = _managedPan;
        if (previous == null) return;
        try
        {
            await Task.Delay(PanCloseGrace, token).ConfigureAwait(false);
            RefreshAddresses();
            lock (_stateGate)
            {
                if (token.IsCancellationRequested || !UsePan || _session != null ||
                    !previous.Equals(_managedPan)) return;
            }
            QueueAutoStop();
        }
        catch (OperationCanceledException) { }
    }
}
