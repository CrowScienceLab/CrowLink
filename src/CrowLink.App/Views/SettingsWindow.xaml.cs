using System.Windows;
using CrowLink.Services.Theming;
using CrowLink.ViewModels;
using CrowLink.Services.Updates;

namespace CrowLink.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        UpdateButton.Content = UpdateFlow.ButtonLabel;
        UpdateHint.Text = UpdateService.IsPackagedInstallation
            ? "이 설치본은 Microsoft Store에서 업데이트를 확인하고 설치합니다."
            : "GitHub에서 설치 파일을 내려받고 SHA-256을 확인한 뒤 설치할 수 있습니다.";
        DataContext = viewModel;
        SourceInitialized += (_, _) => WindowAppearance.ApplyFrame(this, viewModel.SelectedTheme.Key != ThemeService.CrowTheme);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ((SettingsViewModel)DataContext).Apply();
            DialogResult = true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(exception.Message, "설정 확인", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "확인 중…";
        try { await UpdateFlow.RunAsync(this, manual: true); }
        finally { UpdateButton.Content = UpdateFlow.ButtonLabel; UpdateButton.IsEnabled = true; }
    }
}
