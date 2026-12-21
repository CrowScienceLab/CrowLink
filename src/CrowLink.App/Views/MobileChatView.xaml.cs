using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CrowLink.Services.Mobile;
using Microsoft.Win32;

namespace CrowLink.Views;

public partial class MobileChatView : UserControl
{
    private readonly MobileChatService _chat;
    private readonly ObservableCollection<ChatRow> _rows = [];
    private readonly ObservableCollection<DraftFile> _draftFiles = [];
    private byte[]? _draftImage;
    private sealed record ChatRow(MobileChatMessage Message, ImageSource? Preview);
    private sealed record DraftFile(string Path, string Name);
    public MobileChatView(MobileChatService chat)
    {
        InitializeComponent(); _chat = chat; History.ItemsSource = _rows; DraftFiles.ItemsSource = _draftFiles;
        chat.Reset += () => Dispatcher.BeginInvoke(() => { _rows.Clear(); _draftFiles.Clear(); _draftImage = null; DraftImage.Source = null; DraftImage.Visibility = Visibility.Collapsed; Draft.Clear(); });
        chat.Changed += message => Dispatcher.BeginInvoke(() =>
        {
            var index = _rows.ToList().FindIndex(r => r.Message.Id == message.Id);
            var preview = index >= 0 ? _rows[index].Preview : null;
            if (preview is null && message.ImageData is { } imageData)
            {
                try
                {
                    using var stream = new MemoryStream(imageData, false);
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if ((long)decoder.Frames[0].PixelWidth * decoder.Frames[0].PixelHeight <= 16000000)
                    {
                        var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.StreamSource = stream;
                        bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 500; bitmap.EndInit(); bitmap.Freeze(); preview = bitmap;
                    }
                }
                catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or InvalidOperationException) { /* Raw file remains available even when preview fails. */ }
            }
            var row = new ChatRow(message, preview);
            if (index >= 0) _rows[index] = row; else { _rows.Add(row); HistoryScroll.ScrollToEnd(); }
            if (message.State == "완료") Notice.Text = message.IsText ? "전송 완료 · 텍스트는 복사만 가능합니다." : "전송 완료 · 수락한 자료는 수신 기기에 저장됩니다. 휴대폰은 브라우저 다운로드 목록에서 확인하세요.";
        });
    }
    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    private ChatRow? Row(object sender) => (sender switch { FrameworkElement e => e.DataContext, FrameworkContentElement e => e.DataContext, _ => null }) as ChatRow;
    private async void Accept_Click(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) await Run(() => _chat.DecideAsync(r.Message.Id, true)); }
    private async void Reject_Click(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) await Run(() => _chat.DecideAsync(r.Message.Id, false)); }
    private async void Cancel_Click(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) await Run(() => _chat.CancelAsync(r.Message.Id)); }
    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(_chat.DownloadFolder); Process.Start(new ProcessStartInfo(_chat.DownloadFolder) { UseShellExecute = true }); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        if (Row(sender) is not { } row || !row.Message.CanDownload) return;
        try
        {
            Directory.CreateDirectory(_chat.DownloadFolder);
            var picker = new SaveFileDialog { FileName = row.Message.Name, InitialDirectory = _chat.DownloadFolder, Filter = "모든 파일|*.*" };
            if (picker.ShowDialog() != true) return;
            await _chat.SaveAsync(row.Message.Id, picker.FileName);
            Notice.Text = "선택한 위치에 다운로드했습니다. 상단 버튼으로 기본 수신 폴더도 열 수 있습니다.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (Row(sender) is not { } row) return;
        try
        {
            if (row.Message.Kind == "text") Clipboard.SetText(row.Message.Text);
            else if (row.Message.ImageData is { } imageData && row.Preview is not null)
            {
                using var stream = new MemoryStream(imageData, false); var image = new BitmapImage(); image.BeginInit(); image.StreamSource = stream;
                image.CacheOption = BitmapCacheOption.OnLoad; image.EndInit(); image.Freeze(); Clipboard.SetImage(image);
            }
            else { Notice.Text = "미리보기 불가 이미지는 다운로드로 원본 파일을 사용하세요."; return; }
            Notice.Text = "PC 클립보드에 복사했습니다.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    private void Paste()
    {
        if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
        {
            if (_draftFiles.Count >= 8) throw new IOException("초안에는 이미지 포함 8개까지 첨부할 수 있습니다.");
            if ((long)image.PixelWidth * image.PixelHeight > 16000000) throw new IOException("이미지는 1,600만 화소까지입니다. 파일로 첨부하세요.");
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var data = new MemoryStream(); encoder.Save(data);
            if (data.Length > 12 * 1024 * 1024) throw new IOException("채팅 이미지는 12MB까지입니다. 파일로 첨부하세요.");
            _draftImage = data.ToArray(); DraftImage.Source = image; DraftImage.Visibility = Visibility.Visible;
            Notice.Text = "이미지가 초안에 추가됐습니다. 전송 버튼을 눌러 보내세요.";
        }
        else if (Clipboard.ContainsText()) Draft.SelectedText = Clipboard.GetText();
    }
    private void Paste_Click(object sender, RoutedEventArgs e) { try { Paste(); } catch (Exception ex) { Notice.Text = ex.Message; } }
    private void Draft_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!Clipboard.ContainsImage()) return;
        e.CancelCommand(); Paste_Click(sender, new RoutedEventArgs());
    }
    private void Clear_Click(object sender, RoutedEventArgs e) { Draft.Clear(); _draftFiles.Clear(); _draftImage = null; DraftImage.Source = null; DraftImage.Visibility = Visibility.Collapsed; Notice.Text = "초안을 비웠습니다."; }
    private void RemoveDraft_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.DataContext is DraftFile file) _draftFiles.Remove(file); }
    private async void Send_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        if (!_chat.Connected) throw new IOException("먼저 휴대폰을 연결하세요.");
        if (!string.IsNullOrWhiteSpace(Draft.Text)) { await _chat.SendTextAsync(Draft.Text); Draft.Clear(); }
        if (_draftImage is { } image)
        {
            await _chat.OfferImageAsync(image); _draftImage = null; DraftImage.Source = null; DraftImage.Visibility = Visibility.Collapsed;
        }
        foreach (var file in _draftFiles.ToArray()) { await _chat.OfferFileAsync(file.Path); _draftFiles.Remove(file); }
    });
    private async void Attach_Click(object sender, RoutedEventArgs e)
    {
        if (!_chat.Connected) { Notice.Text = "먼저 휴대폰을 연결하세요."; return; }
        var picker = new OpenFileDialog { Multiselect = true, Filter = "모든 파일|*.*" };
        if (picker.ShowDialog() == true) await Run(() =>
        {
            foreach (var path in picker.FileNames)
            {
                if (_draftFiles.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;
                if (_draftFiles.Count + (_draftImage is null ? 0 : 1) >= 8) throw new IOException("초안에는 이미지 포함 8개까지 첨부할 수 있습니다.");
                if (new FileInfo(path).Length > MobileChatService.MaximumFileBytes) throw new IOException("파일은 64MB까지입니다.");
                _draftFiles.Add(new(path, Path.GetFileName(path)));
            }
            Notice.Text = "파일이 초안에 추가됐습니다. 잘못 고른 파일은 삭제하고 전송을 누르세요.";
            return Task.CompletedTask;
        });
    }
}
