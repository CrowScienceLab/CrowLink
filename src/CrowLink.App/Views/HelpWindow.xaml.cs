using System.Windows;
using CrowLink.Services.Theming;
using CrowLink.Services.Updates;

namespace CrowLink.Views;

public partial class HelpWindow : Window
{
    public HelpWindow(bool isSkyTheme)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowAppearance.ApplyFrame(this, isSkyTheme);
    }

    private void BluetoothHelp_Click(object sender, RoutedEventArgs e)
    {
        if (new BluetoothGuideWindow(true) { Owner = this }.ShowDialog() == true) DialogResult = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
