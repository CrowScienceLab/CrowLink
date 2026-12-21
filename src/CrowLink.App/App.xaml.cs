using System.Windows;
using System.Windows.Threading;
using CrowLink.Services;
using CrowLink.Services.Updates;
using CrowLink.ViewModels;
using CrowLink.Views;

namespace CrowLink;

public partial class App : Application
{
    private AppHost? _host;
    private AppInstance? _instance;
    private bool _activationPending;

    private void ActivateExistingWindow()
    {
        if (MainWindow is not { } window) { _activationPending = true; return; }
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    public App()
    {
        if (!AppContext.TryGetSwitch("CrowLink.DisableGlobalExceptionDialogs", out var disableDialogs) || !disableDialogs)
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
        }

        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (AppContext.TryGetSwitch("CrowLink.DisableStartup", out var disableStartup) && disableStartup) return;

        try
        {
            _instance = new AppInstance(() => Dispatcher.BeginInvoke(ActivateExistingWindow));
            if (!_instance.IsPrimary) { Shutdown(); return; }
            _host = await AppHost.CreateAsync().ConfigureAwait(true);
            _host.Theme.Apply(_host.Settings.Current.Theme);
            var viewModel = new MainViewModel(_host);
            var window = new MainWindow(viewModel);
            MainWindow = window;
            window.Show();
            if (_activationPending) ActivateExistingWindow();
            var startPan = false;
            if (!_host.Settings.Current.BluetoothGuideSeen)
            {
                startPan = new BluetoothGuideWindow { Owner = window }.ShowDialog() == true;
                _host.Settings.Current.BluetoothGuideSeen = true;
                if (startPan)
                {
                    _host.Settings.Current.PreferBluetoothPan = true;
                    _host.MobileTouchpad.SelectNetwork(true);
                }
                await _host.Settings.SaveAsync();
            }
            await viewModel.StartAsync().ConfigureAwait(true);
            if (startPan) viewModel.ShowMobileCommand.Execute(null);
            await OfferStoreDesktopShortcutAsync(window);
            _ = CheckForUpdatesOnStartupAsync(window);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"CrowLink를 시작하지 못했습니다.\n\n{exception.Message}",
                "CrowLink",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private Task CheckForUpdatesOnStartupAsync(Window owner) =>
        UpdateFlow.RunAsync(owner, manual: false);

    private async Task OfferStoreDesktopShortcutAsync(Window owner)
    {
        if (_host is null || !UpdateService.IsPackagedInstallation || _host.Settings.Current.DesktopShortcutPrompted) return;
        try
        {
            var answer = MessageBox.Show(owner, "바탕화면에 CrowLink 바로가기를 만들까요?", "CrowLink 바로가기", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes)
            {
                var icon = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrowLink", "CrowLink.ico");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(icon)!);
                using (var source = GetResourceStream(new Uri("pack://application:,,,/Assets/CrowLink.ico")).Stream)
                using (var destination = System.IO.File.Create(icon)) source.CopyTo(destination);
                var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("바로가기 생성 서비스를 찾지 못했습니다.");
                var shell = Activator.CreateInstance(type)!;
                object? shortcut = null;
                try
                {
                    dynamic automation = shell;
                    shortcut = automation.CreateShortcut(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CrowLink.lnk"));
                    dynamic link = shortcut;
                    link.TargetPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    link.Arguments = "shell:AppsFolder\\" + global::Windows.ApplicationModel.Package.Current.Id.FamilyName + "!App";
                    link.IconLocation = icon + ",0";
                    link.Description = "CrowLink";
                    link.Save();
                }
                finally
                {
                    if (shortcut is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
                    System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
                }
            }
            _host.Settings.Current.DesktopShortcutPrompted = true;
            await _host.Settings.SaveAsync();
        }
        catch (Exception exception) { await _host.Log.WarningAsync($"바탕화면 바로가기 생성 실패: {exception.Message}"); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            try
            {
                _host.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine(exception);
            }
        }

        _instance?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryLogFatal("Unhandled UI exception", e.Exception);
        e.Handled = true;

        try
        {
            MessageBox.Show(
                $"처리하지 못한 오류가 발생하여 CrowLink를 종료합니다.\n\n{e.Exception.Message}\n\n로그: %LOCALAPPDATA%\\CrowLink\\logs\\crowlink.log",
                "CrowLink 오류",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            Shutdown(1);
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            TryLogFatal("Unhandled background exception", exception);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        TryLogFatal("Unobserved task exception", e.Exception);
        e.SetObserved();
    }

    private void TryLogFatal(string message, Exception exception)
    {
        try
        {
            _host?.Log.ErrorAsync(message, exception).GetAwaiter().GetResult();
        }
        catch (Exception logException)
        {
            System.Diagnostics.Debug.WriteLine(logException);
        }
    }
}
