using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using CrowLink.Services;

using CrowLink.Services.Mobile;

namespace CrowLink.Views;

public partial class WirelessWindow : Window
{
    private readonly AppHost _host;
    private readonly CancellationTokenSource _closed = new();
    public WirelessWindow(AppHost host)
    {
        InitializeComponent(); _host = host; Title = $"{AppIdentity.Title} · LAN 연결 안내";
        StatusText.Text = "연결할 상대 PC의 승인이 필요합니다.";
        PortBox.Text = host.Settings.Current.TcpPort.ToString();
        TargetText.Text = $"CrowLink: {host.Settings.Current.DeviceName} · Windows PC: {Environment.MachineName}";
        RefreshMobileState();

        host.MobileTouchpad.StateChanged += MobileStateChanged;
        Closed += (_, _) => { host.MobileTouchpad.StateChanged -= MobileStateChanged; _closed.Cancel(); };
    }
    private void MobileStateChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(RefreshMobileState);
    private void RefreshMobileState() => MobileStateText.Text = _host.MobileTouchpad.IsRunning
        ? _host.MobileTouchpad.MobileUrl is not { } url
            ? $"{_host.MobileTouchpad.NetworkLabel} 연결 대기 중"
            : $"{_host.MobileTouchpad.NetworkLabel} · {url}\n연결 코드: {_host.MobileTouchpad.PairingCode} · PC 연결 승인이 추가로 필요합니다."
        : "Mobile 서버 꺼짐 · PC의 Mobile 메뉴를 먼저 여세요.";
    private async Task RunAsync(Func<Task> action)
    {
        ManualButton.IsEnabled = false;
        try { await action(); }
        catch (OperationCanceledException) { StatusText.Text = "연결을 중지했습니다."; }
        catch (Exception e) { StatusText.Text = $"연결 실패: {e.Message}"; await _host.Log.ErrorAsync("Wireless action", e); }
        finally { ManualButton.IsEnabled = true; }
    }
    private async void ManualConnect_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (!IPAddress.TryParse(AddressBox.Text.Trim(), out var ip) || !MobileTouchpadService.IsPrivateOrLocal(ip))
            throw new ArgumentException("사설 IPv4 주소를 입력하세요.");
        if (!int.TryParse(PortBox.Text, out var port) || port is < 1 or > 65535) throw new ArgumentException("TCP 포트를 확인하세요.");
        var tcp = new TcpClient(ip.AddressFamily) { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try { await tcp.ConnectAsync(ip, port, timeout.Token); await _host.Connections.ConnectStreamAsync(tcp.GetStream(), tcp, ip, "LAN", timeout.Token); }
        catch { tcp.Dispose(); throw; }
        StatusText.Text = "PC 연결 완료 · Control에서 입력 공유를 시작하세요.";
    });
}
