using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace CrowLink.Services.Mobile;

internal sealed record MobileAddress(IPAddress Ip, bool IsPan, bool Physical, bool Gateway, long Speed)
{
    internal static bool IsBluetooth(string description) =>
        description.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
        description.Contains("블루투스", StringComparison.OrdinalIgnoreCase) ||
        description.Contains("BTHPAN", StringComparison.OrdinalIgnoreCase);

    internal static MobileAddress[] Discover()
    {
        var addresses = new List<MobileAddress>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                try
                {
                    var info = adapter.GetIPProperties();
                    var description = adapter.Description;
                    var pan = IsBluetooth(description);
                    var physical = adapter.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet &&
                        !description.Contains("virtual", StringComparison.OrdinalIgnoreCase) &&
                        !description.Contains("hyper-v", StringComparison.OrdinalIgnoreCase) &&
                        !description.Contains("wsl", StringComparison.OrdinalIgnoreCase);
                    var gateway = info.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !g.Address.Equals(IPAddress.Any));
                    foreach (var address in info.UnicastAddresses)
                    {
                        if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                            address.DuplicateAddressDetectionState is DuplicateAddressDetectionState.Preferred or DuplicateAddressDetectionState.Deprecated)
                            addresses.Add(new(address.Address, pan, physical, gateway, adapter.Speed));
                    }
                }
                catch (NetworkInformationException) { /* Adapter removed during enumeration. */ }
            }
        }
        catch (NetworkInformationException) { return []; }
        return addresses.ToArray();
    }

    internal static IPAddress? Select(IEnumerable<MobileAddress> addresses, bool pan) =>
        addresses.Where(a => a.IsPan == pan && a.Ip.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(a.Ip) && MobileTouchpadService.IsPrivateOrLocal(a.Ip) &&
                !(pan && a.Ip.GetAddressBytes() is [169, 254, _, _]))
            .OrderByDescending(a => a.Physical)
            .ThenByDescending(a => a.Gateway)
            .ThenByDescending(a => a.Speed)
            .Select(a => a.Ip).FirstOrDefault();
}

public sealed partial class MobileTouchpadService
{
    private volatile MobileAddress[] _addresses = [];
    private readonly object _refreshGate = new();
    internal Func<MobileAddress[]> ReadAddresses { get; init; } = MobileAddress.Discover;
    private volatile bool _usePan;
    public bool UsePan => _usePan;
    public string NetworkLabel => UsePan ? "블루투스 테더링" : "Wi-Fi / 유선 LAN";
    public string? MobileUrl => MobileAddress.Select(_addresses, UsePan) is { } ip
        ? $"http://{ip}:{_settings.MobileTouchpadPort}/mobile" : null;

    public void SelectNetwork(bool pan)
    {
        lock (_stateGate)
        {
            if (_session is not null || pan == _usePan) return;
            _usePan = pan;
            _pairingCode = CreatePairingCode();
        }
        RefreshAddresses();
    }

    public void RefreshAddresses()
    {
        Guid? expired = null;
        lock (_refreshGate)
        {
            var addresses = ReadAddresses();
            lock (_stateGate)
            {
                if (_usePan && MobileAddress.Select(_addresses, true) is { } old &&
                    !old.Equals(MobileAddress.Select(addresses, true)))
                {
                    _pairingCode = CreatePairingCode();
                    expired = _session?.SessionId;
                }
                var pan = MobileAddress.Select(addresses, true);
                if (_managedPan != null && !_managedPan.Equals(pan)) _managedPan = null;
                if (_awaitPanUntil > DateTimeOffset.UtcNow && pan != null) { _managedPan = pan; _awaitPanUntil = default; }
                _addresses = addresses;
            }
        }
        if (expired is { } id) _ = DisconnectAsync("PAN 주소 변경 · 휴대폰 재인증 대기", CancellationToken.None, id);
        NotifyStateChanged();
    }

    private void NetworkChanged(object? sender, EventArgs args) => RefreshAddresses();

    private bool AcceptsAddress(IPAddress local)
    {
        lock (_stateGate)
        {
            if (UsePan) return local.Equals(MobileAddress.Select(_addresses, true));
            return IPAddress.IsLoopback(local) || _addresses.Any(a => !a.IsPan && a.Ip.Equals(local));
        }
    }
}
