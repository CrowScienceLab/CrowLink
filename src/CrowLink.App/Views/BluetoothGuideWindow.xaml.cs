using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CrowLink.Views;

public partial class BluetoothGuideWindow : Window
{
    private static readonly (string Label, string Title, string Body, string Tip)[] Pages =
    [
        ("기기 등록", "PC와 휴대폰을 페어링하세요", "두 기기의 Bluetooth를 켜고 Windows에서 장치 추가 → Bluetooth → 내 휴대폰을 선택하세요. 두 화면에 같은 숫자가 보이면 승인하세요.", "이미 페어링한 기기는 다시 등록할 필요가 없습니다. Wi-Fi로만 사용하려면 ‘나중에’를 누르세요."),
        ("테더링", "휴대폰에서 테더링을 켜세요", "Android는 설정에서 ‘블루투스 테더링’을 찾아 켜세요. iPhone은 설정 → 개인용 핫스팟 → 다른 사람의 연결 허용을 켜세요.", "갤럭시에서 연결을 확인했습니다. 다른 Android 기기와 iPhone은 미검증입니다. 모바일 데이터 요금이 발생할 수 있습니다."),
        ("PAN 연결", "PC가 연결할 휴대폰을 확인하세요", "페어링한 휴대폰이 한 대면 다음 단계에서 연결 시작을 누를 때 PC가 개인 영역 네트워크(PAN)에 연결을 시도합니다.", "여러 대가 등록돼 있으면 Windows 장치에서 원하는 휴대폰의 PAN 참가 → 액세스 지점 → 연결을 선택하세요."),
        ("QR 인증", "마지막으로 QR을 스캔하세요", "아래 버튼으로 연결을 시작하세요. PC에 QR이 나타나면 휴대폰 카메라로 스캔하고 브라우저에서 6자리 코드를 입력한 뒤 PC에서 승인하세요.", "휴대폰 인증 완료가 표시되면 터치패드와 채팅을 사용할 수 있습니다. 종료 시 PAN 해제를 시도하며, 이 연결을 이용하던 PC 인터넷도 끊길 수 있습니다.")
    ];
    private int _index;
    private bool _help;
    public BluetoothGuideWindow(bool help = false)
    {
        InitializeComponent();
        _help = help;
        RenderStep();
    }
    private void RenderStep()
    {
        Help.Visibility = _help ? Visibility.Visible : Visibility.Collapsed;
        Steps.Visibility = _help ? Visibility.Collapsed : Visibility.Visible;
        TitleText.Text = _help ? "블루투스 도움말" : "블루투스 연결 시작하기";
        Switch.Content = _help ? "단계별 안내" : "문제 해결";
        Dismiss.Content = _help ? "닫기" : "나중에";
        Back.Visibility = _help || _index == 0 ? Visibility.Collapsed : Visibility.Visible;
        Next.Content = _help ? "단계별 안내" : _index == Pages.Length - 1 ? "블루투스 연결 시작" : "다음 →";
        Switch.Visibility = _help ? Visibility.Collapsed : Visibility.Visible;
        OpenSettings.Visibility = _index is 0 or 2 ? Visibility.Visible : Visibility.Collapsed;
        var page = Pages[_index];
        Heading.Text = page.Title;
        Instructions.Text = page.Body;
        Hint.Text = page.Tip;
        Progress.Children.Clear();
        for (int i = 0; i < Pages.Length; i++)
        {
            var brush = (Brush)FindResource(i == _index ? "AccentTextBrush" : i < _index ? "SuccessBrush" : "SoftTextBrush");
            Progress.Children.Add(new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 3), BorderBrush = brush, Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock { Text = $"{i + 1:D2}   {Pages[i].Label}", Foreground = brush,
                    FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) }
            });
        }
    }
    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_help) _help = false;
        else if (_index == Pages.Length - 1) { DialogResult = true; return; }
        else _index++;
        RenderStep();
    }
    private void Back_Click(object sender, RoutedEventArgs e) { if (_index > 0) _index--; RenderStep(); }
    private void Switch_Click(object sender, RoutedEventArgs e) { _help = !_help; RenderStep(); }
    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(_index == 0 ? "ms-settings:bluetooth" : "ms-settings:connecteddevices") { UseShellExecute = true })?.Dispose(); }
        catch (Exception) { Hint.Text = "Windows 설정에서 Bluetooth 및 장치 메뉴를 직접 여세요."; }
    }
}
