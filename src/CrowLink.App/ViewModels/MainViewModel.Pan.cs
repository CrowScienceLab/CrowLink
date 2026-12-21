using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using CrowLink.Services.Mobile;
using CrowLink.Utilities;

namespace CrowLink.ViewModels;

public sealed partial class MainViewModel
{
    private CancellationTokenSource? _panAttempt;
    private string _panStatus = "";
    private bool _panClosed;
    private bool _panBusy;
    private int _retryCount;
    private DateTimeOffset? _retryAt;
    private readonly System.Windows.Threading.DispatcherTimer _panWatch = new() { Interval = TimeSpan.FromSeconds(3) };

    public string MobileNetworkState => !_host.MobileTouchpad.IsRunning ? "모바일 서버 꺼짐"
        : _qrUrl == null ? NetworkLabel + " 대기 중" : (IsPanSelected ? "Bluetooth PAN 연결됨" : "LAN 주소 확인됨");
    public string MobileAuthState => IsMobileSessionActive ? "휴대폰 인증 완료"
        : _qrUrl == null ? "휴대폰 미연결" : "휴대폰 인증 대기";

    private void PollPan()
    {
        if (_panClosed || !IsMobileSelected || !IsPanSelected || !_host.MobileTouchpad.IsRunning) return;
        if (_retryAt <= DateTimeOffset.UtcNow && !_panBusy && _qrUrl == null)
        {
            _retryCount++;
            ResetPanAttempt();
        }
        _host.MobileTouchpad.RefreshAddresses();
    }
    private string? _probeUrl;
    private string _probeResult = "";
    private int _probeVersion;
    private static readonly HttpClient PanProbe = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(3)
    };
    public RelayCommand OpenBluetoothCommand { get; }
    public Visibility PanHelpVisibility => IsPanSelected && _qrUrl is null && !IsMobileSessionActive
        ? Visibility.Visible : Visibility.Collapsed;
    public string RefreshNetworkLabel => IsPanSelected && _qrUrl is null && !_panBusy && _host.MobileTouchpad.IsRunning
        ? "PAN 다시 연결" : "주소 새로고침";

    private string PanGuide => !_host.MobileTouchpad.IsRunning
        ? "서버를 시작하면 페어링된 휴대폰의 PAN 연결을 시도합니다. PC가 휴대폰 데이터를 사용할 수 있습니다."
        : _qrUrl is not null
            ? _probeResult.Length > 0 ? _probeResult : "PAN 주소 확인 · 휴대폰 접속 대기 중"
            : "휴대폰에서 블루투스 테더링 또는 개인용 핫스팟을 켜세요. PC가 휴대폰 데이터를 사용할 수 있습니다.\n" + _panStatus;

    private async void ChooseNetwork(bool pan)
    {
        if (pan == IsPanSelected || !CanSelectNetwork) return;
        _host.MobileTouchpad.SelectNetwork(pan);
        if (IsPanSelected != pan) return;
        _host.Settings.Current.PreferBluetoothPan = pan;
        try { await _host.Settings.SaveAsync(); }
        catch (Exception ex) { await _host.Log.ErrorAsync("Mobile network preference save failed", ex); }
    }

    private void RefreshNetwork()
    {
        if (IsPanSelected && !_host.MobileTouchpad.IsRunning)
        {
            ShowMobileCommand.Execute(null);
            return;
        }
        _retryCount = 0;
        if (!_panBusy) ResetPanAttempt();
        else SetPanStatus("Windows에서 PAN 연결을 확인하는 중입니다. 잠시 기다려 주세요.");
        _probeUrl = null;
        _host.MobileTouchpad.RefreshAddresses();
    }

    internal static async Task<bool> CheckMobileServerAsync(string mobileUrl)
    {
        try
        {
            var health = new Uri(new Uri(mobileUrl), "/health");
            return await PanProbe.GetStringAsync(health) == "{\"status\":\"ok\"}";
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or UriFormatException)
        {
            return false;
        }
    }

    private async Task CheckPanAddressAsync(string? url)
    {
        if (_probeUrl == url) return;
        _probeUrl = url;
        int version = ++_probeVersion;
        _probeResult = url == null ? "" : "PAN 주소 확인 · PC 모바일 서버를 점검하고 있습니다…";
        OnPropertyChanged(nameof(NetworkGuide));
        if (url == null) return;
        var reachable = await CheckMobileServerAsync(url);
        if (version != _probeVersion || _panClosed || _qrUrl != url || !IsPanSelected) return;
        _probeResult = reachable
            ? $"PC 서버 정상 ({DateTime.Now:HH:mm:ss}) · 휴대폰으로 현재 QR을 스캔하세요. 주소 변경 시 이전 탭은 닫아 주세요."
            : "PAN 주소는 있지만 PC 서버가 응답하지 않습니다. 중복 실행 여부를 확인한 뒤 서버를 다시 시작하세요.";
        OnPropertyChanged(nameof(NetworkGuide));
    }

    private void OpenBluetoothSettings()
    {
        try { Process.Start(new ProcessStartInfo(PanSettingsDialog.SettingsUri) { UseShellExecute = true }); }
        catch (Exception) { SetPanStatus("Windows 설정 → Bluetooth 및 장치 → 장치에서 휴대폰의 PAN 가입을 선택하세요."); }
    }

    private void SetPanStatus(string message)
    {
        _panStatus = message;
        OnPropertyChanged(nameof(NetworkGuide));
        OnPropertyChanged(nameof(RefreshNetworkLabel));
    }

    internal void CancelPanConnection()
    {
        _panClosed = true;
        _panWatch.Stop();
        ResetPanAttempt();
    }

    private void ResetPanAttempt()
    {
        _retryAt = null;
        var old = _panAttempt;
        _panAttempt = null;
        old?.Cancel();
        old?.Dispose();
        _panBusy = false;
        SetPanStatus("");
    }

    private void UpdatePanConnection()
    {
        _panWatch.IsEnabled = !_panClosed && IsMobileSelected && IsPanSelected && _host.MobileTouchpad.IsRunning;
        _ = CheckPanAddressAsync(!_panClosed && IsMobileSelected && IsPanSelected && !IsMobileSessionActive ? _qrUrl : null);
        if (_panClosed || !IsMobileSelected || !IsPanSelected || !_host.MobileTouchpad.IsRunning ||
            IsMobileSessionActive || _qrUrl is not null)
        {
            _retryCount = 0;
            if (_panAttempt != null) ResetPanAttempt();
            return;
        }
        if (_panAttempt != null) return;
        _panAttempt = new CancellationTokenSource();
        _ = WaitForPanAsync(_panAttempt.Token);
    }

    private void SchedulePanRetry(string reason)
    {
        if (_retryCount >= 3)
        {
            SetPanStatus(reason + " 테더링을 확인하고 PAN 다시 연결을 누르세요.");
            return;
        }
        _retryAt = DateTimeOffset.UtcNow.AddSeconds(20);
        SetPanStatus(reason + $" 20초 후 자동 재시도 ({_retryCount + 1}/3)");
    }

    private async Task WaitForPanAsync(CancellationToken token)
    {
        const string manual = "Windows 장치 열기 → 휴대폰 → PAN 가입 → 액세스 지점";
        _panBusy = true;
        SetPanStatus("자동 연결 중 · Windows 설정이 열리면 연결 결과를 기다려 주세요.");
        try
        {
            // Keep the mobile screen responsive while Windows populates its device menu.
            await Task.Delay(400, token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(85));
            var result = await WindowsPanConnection.RequestAsync(PanAction.Connect, timeout.Token, _host.MobileTouchpad.PanJoinRequested).WaitAsync(timeout.Token);
            token.ThrowIfCancellationRequested();
            if (result == PanResult.Requested)
            {
                SetPanStatus("Windows에 연결을 요청했습니다. PAN 주소를 기다리고 있습니다…");
                for (int i = 0; i < 20; i++)
                {
                    await Task.Delay(1000, token);
                    _host.MobileTouchpad.RefreshAddresses();
                    token.ThrowIfCancellationRequested();
                }
                SchedulePanRetry("PAN 주소를 받지 못했습니다.");
                return;
            }
            if (result is PanResult.PhoneOffline or PanResult.DirectOnly)
            {
                SchedulePanRetry("테더링 액세스 지점 응답 대기 중.");
                return;
            }
            SetPanStatus(result switch
            {
                PanResult.NoPhone => "페어링된 휴대폰이 없습니다. Windows 장치에서 먼저 페어링하세요.",
                PanResult.MultiplePhones => "휴대폰이 여러 대입니다. " + manual,

                _ => "자동 연결을 사용할 수 없습니다. " + manual
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!token.IsCancellationRequested) SetPanStatus("Windows 연결을 확인하세요. " + manual);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _panBusy = false;
                OnPropertyChanged(nameof(RefreshNetworkLabel));
            }
        }
    }
}
