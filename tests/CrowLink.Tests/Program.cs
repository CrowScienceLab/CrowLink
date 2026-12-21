using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CrowLink.Models;
using CrowLink.Protocol;
using CrowLink.Services;
using CrowLink.Services.Clipboard;
using CrowLink.Services.Logging;
using CrowLink.Services.Network;
using CrowLink.Services.Security;
using CrowLink.Services.Settings;
using CrowLink.Services.Theming;
using CrowLink.Services.RemoteMouse;
using CrowLink.Services.Explorer;
using CrowLink.Services.Mobile;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CrowLink.Utilities;
using CrowLink.ViewModels;
using CrowLink.Views;

if (args is ["--pan-probe" or "--pan-settings-probe"])
{
    Console.WriteLine(await WindowsPanConnection.RequestAsync(args[0] == "--pan-probe" ? PanAction.InspectMenu : PanAction.InspectSettings, CancellationToken.None));
    return 0;
}
if (args.Length == 2 && args[0] == "--cache-crash-child") { await MobileCacheRegression.CrashChildAsync(args[1]); return 0; }
var tests = new (string Name, Func<Task> Run)[]
{
    ("Slow transfer remains active", MobileChatRegression.SlowAsync),
    ("Rejected images preserve quota", MobileChatRegression.QuotaAsync),
    ("Completed files survive cleanup", MobileChatRegression.PreserveAsync),
    ("2.01 picker recovery, token revocation and background expiry", MobilePickerRegression.RunAsync),
    ("2.01 unsaved receive cache removed on process crash", MobileCacheRegression.RunAsync),
    ("2.01 fragmented photo upload keeps connection", MobileChatRegression.FragmentedPhotoAsync),
    ("2.01 WebSocket continuation and framing safeguards", MobileWebSocketRegression.RunAsync),
    ("2.01 chat acceptance, binary integrity and session isolation", MobileChatRegression.RunAsync),
    ("2.01 PC disconnect cleans pending chat transfers", MobileChatRegression.ExplicitDisconnectAsync),
    ("Protocol framing round trip", ProtocolRoundTripAsync),
    ("TCP clipboard and control regression", ConnectionRegression.RunAsync),
    ("System name and explicit alias", ConnectionRegression.SettingsNameAsync),
    ("Large mobile content framing", ConnectionRegression.LargeWebSocketFrameAsync),
    ("1.8 quick-transfer policy and edge behavior", Regression18.PolicyAsync),
    ("File chunk round trip", FileChunkRoundTripAsync),
    ("File ownership and receipt approval", SecurityRegression.FileOwnershipAsync),
    ("Path traversal rejection", PathTraversalRejectionAsync),
    ("Duplicate file naming", DuplicateNamingAsync),
    ("Progress binding is one-way", ProgressBindingIsOneWayAsync),
    ("Transfer cancellation state", TransferCancellationStateAsync),
    ("Theme names normalize", ThemeNamesNormalizeAsync),
    ("Trusted devices still require approval", TrustedDeviceStillRequiresApprovalAsync),
    ("Connect auto approval is explicit", ConnectAutoApprovalIsExplicitAsync),
    ("Clipboard protocol payloads", ClipboardProtocolPayloadsAsync),
    ("Remote mouse protocol payloads", RemoteMouseProtocolPayloadsAsync),
    ("Keyboard protocol payloads", KeyboardProtocolPayloadsAsync),
    ("Explorer bridge protocol payloads", ExplorerBridgeProtocolPayloadsAsync),
    ("Explorer file-drop extraction", ExplorerFileDropExtractionAsync),
    ("Explorer staging cleanup", ExplorerStagingCleanupAsync),
    ("Shortcut policy", ShortcutPolicyAsync),
    ("Korean IME keys preserve virtual key", KoreanImeKeysPreserveVirtualKeyAsync),
    ("Mouse boundary transitions", MouseBoundaryTransitionsAsync),
    ("Per-monitor DPI manifest", PerMonitorDpiManifestAsync),
    ("Pending list stays in drop area", PendingListStaysInDropAreaAsync),
    ("Channel-specific updates and verified installer", UpdateRegression.RunAsync),
    ("Feature navigation uses SVG paths", FeatureNavigationUsesSvgPathsAsync),
    ("Mobile pointer math and network policy", MobilePointerMathAndNetworkPolicyAsync),
    ("Single instance restores primary", AppInstanceAsync),
    ("PAN address changes refresh QR and clear stale routes", PanAddressChangeAsync),
    ("PAN release only for managed and unchanged network", PanReleaseAsync),
    ("PAN menu selection and saved network", PanMenuAsync),
    ("Wi-Fi and Bluetooth PAN address separation", MobileNetworksAsync),
    ("Mobile QR structure", MobileQrStructureAsync),
    ("Mobile web server and pairing", MobileWebServerAndPairingAsync),
    ("Transfer item renders in WPF", TransferItemRendersInWpfAsync),
};

var failures = 0;
var selectedTests = args.Length == 0
    ? tests
    : tests.Where(test => test.Name.Contains(args[0], StringComparison.OrdinalIgnoreCase)).ToArray();
foreach (var test in selectedTests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
        Console.Out.Flush();
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
        Console.Error.Flush();
    }
}

return failures == 0 ? 0 : 1;

static async Task ProtocolRoundTripAsync()
{
    await using var stream = new MemoryStream();
    await using (var writer = new ProtocolSerializer(stream))
    {
        await writer.WriteJsonAsync(
            MessageType.Hello,
            new HelloMessage(1, Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"), "TEST-PC"),
            CancellationToken.None);
        stream.Position = 0;
        var message = await writer.ReadAsync(CancellationToken.None);
        Assert(message.Type == MessageType.Hello, "Message type did not survive framing.");
        var hello = ProtocolSerializer.Deserialize<HelloMessage>(message);
        Assert(hello.DeviceName == "TEST-PC", "Payload did not survive framing.");
    }
}

static Task FileChunkRoundTripAsync()
{
    var id = Guid.NewGuid();
    byte[] data = [1, 2, 3, 4, 5];
    var payload = FileChunkMessage.CreatePayload(id, data);
    var parsed = FileChunkMessage.Parse(payload);
    Assert(parsed.TransferId == id, "Transfer id mismatch.");
    Assert(parsed.Data.Span.SequenceEqual(data), "Chunk content mismatch.");
    return Task.CompletedTask;
}

static Task PathTraversalRejectionAsync()
{
    var root = Path.Combine(Path.GetTempPath(), "CrowLinkPathTest");
    AssertThrows<InvalidDataException>(() => PathSecurity.GetSafeDestination(root, "..\\outside.txt"));
    AssertThrows<InvalidDataException>(() => PathSecurity.GetSafeDestination(root, "C:\\Windows\\System32\\file.txt"));
    foreach (var unsafeName in new[] { "file.txt:payload", "CON.txt", "LPT1.pdf", "folder\\NUL", "trailing. ", "folder\\..\\file.txt" })
        AssertThrows<InvalidDataException>(() => PathSecurity.GetSafeDestination(root, unsafeName));
    var valid = PathSecurity.GetSafeDestination(root, "folder\\file.txt");
    Assert(valid.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase), "Valid path left receive root.");
    return Task.CompletedTask;
}

static Task DuplicateNamingAsync()
{
    var root = Path.Combine(Path.GetTempPath(), "CrowLinkDuplicateTest-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        var original = Path.Combine(root, "photo.jpg");
        File.WriteAllText(original, "existing");
        var available = PathSecurity.GetAvailablePath(original);
        Assert(Path.GetFileName(available) == "photo (1).jpg", "Unexpected collision name.");
    }
    finally
    {
        Directory.Delete(root, true);
    }

    return Task.CompletedTask;
}

static async Task ProgressBindingIsOneWayAsync()
{
    var xamlPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "MainWindow.xaml");
    var xaml = await File.ReadAllTextAsync(xamlPath);
    Assert(
        xaml.Contains("Value=\"{Binding ProgressPercent, Mode=OneWay}\"", StringComparison.Ordinal),
        "ProgressBar.Value must use OneWay because TransferItem.ProgressPercent is read-only.");
}

static Task TransferCancellationStateAsync()
{
    var outgoing = new TransferItem(Guid.NewGuid(), "outgoing.bin", false);
    Assert(outgoing.CanCancel, "A preparing outgoing transfer must be cancellable.");
    outgoing.Status = TransferStatus.Transferring;
    Assert(outgoing.CanCancel, "An active outgoing transfer must be cancellable.");
    outgoing.Status = TransferStatus.Completed;
    Assert(!outgoing.CanCancel, "A completed transfer must not be cancellable.");

    var incoming = new TransferItem(Guid.NewGuid(), "incoming.bin", true)
    {
        Status = TransferStatus.Transferring,
    };
    Assert(!incoming.CanCancel, "The 0.2 cancel button is sender-side only.");
    return Task.CompletedTask;
}

static Task ThemeNamesNormalizeAsync()
{
    Assert(ThemeService.Normalize("sky") == ThemeService.SkyTheme, "Sky theme was not preserved.");
    Assert(ThemeService.Normalize("unknown") == ThemeService.CrowTheme, "Unknown themes must fall back to Crow.");
    return Task.CompletedTask;
}

static async Task TrustedDeviceStillRequiresApprovalAsync()
{
    var settingsPath = Path.Combine(Path.GetTempPath(), $"crowlink-settings-{Guid.NewGuid():N}", "settings.json");
    var settings = new SettingsService(settingsPath);
    await settings.LoadAsync();
    settings.Current.AutoApproveConnect = false;
    var trustedId = Guid.NewGuid();
    settings.Current.TrustedDevices.Add(trustedId);
    await using var log = new LogService();
    var pairing = new PairingService(settings, log);
    var approvalRequests = 0;
    pairing.ApprovalRequested += request =>
    {
        approvalRequests++;
        return Task.FromResult(false);
    };

    var approved = await pairing.RequestApprovalAsync(new PairingRequest(trustedId, "KNOWN-PC", "192.0.2.1"));
    Assert(!approved, "A rejected reconnect must not be accepted.");
    Assert(approvalRequests == 1, "A trusted device reconnect must still invoke approval UI.");
}

static async Task ConnectAutoApprovalIsExplicitAsync()
{
    var settingsPath = Path.Combine(Path.GetTempPath(), $"crowlink-settings-{Guid.NewGuid():N}", "settings.json");
    var settings = new SettingsService(settingsPath);
    await settings.LoadAsync();
    settings.Current.AutoApproveConnect = true;
    await using var log = new LogService();
    var pairing = new PairingService(settings, log);
    var prompted = false;
    pairing.ApprovalRequested += _ =>
    {
        prompted = true;
        return Task.FromResult(false);
    };

    var approved = await pairing.RequestApprovalAsync(new PairingRequest(Guid.NewGuid(), "AUTO-PC", "192.0.2.2"));
    Assert(approved, "Connect auto approval setting must accept the incoming request.");
    Assert(!prompted, "Connect auto approval must not open the approval handler.");
}

static async Task ClipboardProtocolPayloadsAsync()
{
    await using var log = new LogService();
    var settingsService = new SettingsService();
    var settings = settingsService.Current;
    var pairing = new PairingService(settingsService, log);
    await using var connections = new ConnectionService(settings, pairing, log);
    await using var clipboard = new ClipboardSharingService(connections, log);
    await using var stream = new MemoryStream();
    var protocol = new ProtocolSerializer(stream);
    await using var peer = new PeerConnection(
        new DeviceInfo(Guid.NewGuid(), "TEST-PC", System.Net.IPAddress.Loopback, 45100, DateTimeOffset.UtcNow),
        new System.Net.Sockets.TcpClient(),
        protocol);

    await clipboard.SendTextAsync(peer, "CrowLink clipboard");
    var png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
    await clipboard.SendImageAsync(peer, png);
    stream.Position = 0;

    var textFrame = await protocol.ReadAsync(CancellationToken.None);
    Assert(textFrame.Type == MessageType.ClipboardText, "Text clipboard frame type mismatch.");
    Assert(
        ProtocolSerializer.Deserialize<ClipboardTextMessage>(textFrame).Text == "CrowLink clipboard",
        "Text clipboard payload mismatch.");
    var imageFrame = await protocol.ReadAsync(CancellationToken.None);
    Assert(imageFrame.Type == MessageType.ClipboardImage, "Image clipboard frame type mismatch.");
    Assert(imageFrame.Payload.SequenceEqual(png), "Image clipboard payload mismatch.");
    await AssertThrowsAsync<InvalidDataException>(() => clipboard.SendImageAsync(peer, [1, 2, 3]));
}

static async Task RemoteMouseProtocolPayloadsAsync()
{
    await using var stream = new MemoryStream();
    await using var protocol = new ProtocolSerializer(stream);
    var sessionId = Guid.NewGuid();
    await protocol.WriteJsonAsync(
        MessageType.MouseMove,
        new MouseMoveMessage(sessionId, 0.25, 0.75),
        CancellationToken.None);
    stream.Position = 0;
    var frame = await protocol.ReadAsync(CancellationToken.None);
    var move = ProtocolSerializer.Deserialize<MouseMoveMessage>(frame);
    Assert(frame.Type == MessageType.MouseMove, "Remote mouse frame type mismatch.");
    Assert(move.SessionId == sessionId && move.X == 0.25 && move.Y == 0.75, "Remote mouse payload mismatch.");
    Assert(ProtocolSerializer.ProtocolVersion == 5, "CrowLink 1.8 must preserve PC protocol version 5.");
}

static async Task KeyboardProtocolPayloadsAsync()
{
    await using var stream = new MemoryStream();
    await using var protocol = new ProtocolSerializer(stream);
    var sessionId = Guid.NewGuid();
    await protocol.WriteJsonAsync(
        MessageType.KeyboardInput,
        new KeyboardInputMessage(sessionId, 0x41, 0x1E, true, false),
        CancellationToken.None);
    stream.Position = 0;
    var frame = await protocol.ReadAsync(CancellationToken.None);
    var key = ProtocolSerializer.Deserialize<KeyboardInputMessage>(frame);
    Assert(frame.Type == MessageType.KeyboardInput, "Keyboard frame type mismatch.");
    Assert(key.SessionId == sessionId && key.VirtualKey == 0x41 && key.ScanCode == 0x1E && key.IsDown, "Keyboard payload mismatch.");
}

static async Task ExplorerBridgeProtocolPayloadsAsync()
{
    await using var stream = new MemoryStream();
    await using var protocol = new ProtocolSerializer(stream);
    var packageId = Guid.NewGuid();
    var offer = new ExplorerDragOfferMessage(
        packageId,
        [new ExplorerDragItemDescriptor("report.pdf", false, 4096), new ExplorerDragItemDescriptor("images", true, 0)]);
    await protocol.WriteJsonAsync(MessageType.ExplorerDragOffer, offer, CancellationToken.None);
    stream.Position = 0;
    var frame = await protocol.ReadAsync(CancellationToken.None);
    var parsed = ProtocolSerializer.Deserialize<ExplorerDragOfferMessage>(frame);
    Assert(frame.Type == MessageType.ExplorerDragOffer, "Explorer offer frame type mismatch.");
    Assert(parsed.PackageId == packageId && parsed.Items.Count == 2, "Explorer offer payload mismatch.");

    var metadata = new FileMetadataMessage(
        Guid.NewGuid(), Guid.NewGuid(), "report.pdf", 4096, DateTimeOffset.UtcNow, false, true, packageId);
    Assert(metadata.ExplorerPackageId == packageId, "File metadata did not retain the Explorer package id.");
}

static Task ExplorerFileDropExtractionAsync()
{
    var root = Path.Combine(Path.GetTempPath(), $"crowlink-ole-{Guid.NewGuid():N}");
    Directory.CreateDirectory(root);
    var file = Path.Combine(root, "ole-test.txt");
    File.WriteAllText(file, "OLE");
    try
    {
        var data = new System.Windows.DataObject();
        data.SetData(DataFormats.FileDrop, new[] { file });
        Assert(data is System.Runtime.InteropServices.ComTypes.IDataObject, "WPF DataObject must expose the COM IDataObject contract.");
        Assert(OleExplorerDragService.TryExtractFileDrop(data, out var paths), "CF_HDROP/FileDrop was not recognized.");
        Assert(paths.Length == 1 && paths[0] == Path.GetFullPath(file), "Extracted Explorer path mismatch.");
    }
    finally
    {
        Directory.Delete(root, true);
    }

    return Task.CompletedTask;
}

static Task ExplorerStagingCleanupAsync()
{
    var receiveRoot = Path.Combine(Path.GetTempPath(), $"crowlink-staging-{Guid.NewGuid():N}");
    var stagingFolder = Path.Combine(receiveRoot, "package-folder");
    var stagingFile = Path.Combine(receiveRoot, "package-file.txt");
    var outsideFile = Path.Combine(Path.GetTempPath(), $"crowlink-outside-{Guid.NewGuid():N}.txt");
    Directory.CreateDirectory(stagingFolder);
    File.WriteAllText(Path.Combine(stagingFolder, "nested.txt"), "nested");
    File.WriteAllText(stagingFile, "file");
    File.WriteAllText(outsideFile, "outside");
    try
    {
        AssertThrows<InvalidOperationException>(() => ExplorerStagingCleaner.DeleteRoots(receiveRoot, [outsideFile]));
        Assert(File.Exists(outsideFile), "Cleanup must not delete a path outside the receive folder.");
        ExplorerStagingCleaner.DeleteRoots(receiveRoot, [stagingFolder, stagingFile]);
        Assert(!Directory.Exists(stagingFolder) && !File.Exists(stagingFile), "Consumed Explorer staging roots were not deleted.");
    }
    finally
    {
        if (Directory.Exists(receiveRoot))
        {
            Directory.Delete(receiveRoot, true);
        }

        File.Delete(outsideFile);
    }

    return Task.CompletedTask;
}

static Task ShortcutPolicyAsync()
{
    IReadOnlySet<ushort> modifiers = new HashSet<ushort>
    {
        ShortcutPolicy.LeftControl,
        ShortcutPolicy.LeftAlt,
    };
    Assert(ShortcutPolicy.IsEmergencyRelease(modifiers, ShortcutPolicy.Escape, true), "Ctrl+Alt+Esc must be reserved locally.");
    Assert(!ShortcutPolicy.IsEmergencyRelease(modifiers, ShortcutPolicy.Escape, false), "Emergency release must trigger on key-down only.");
    Assert(ShortcutPolicy.IsSecureAttentionSequence(modifiers, ShortcutPolicy.Delete, true), "Ctrl+Alt+Delete must be recognized as secure attention.");
    Assert(!ShortcutPolicy.IsSecureAttentionSequence(new HashSet<ushort>(), ShortcutPolicy.Delete, true), "Delete alone must remain a normal key.");
    return Task.CompletedTask;
}

static Task KoreanImeKeysPreserveVirtualKeyAsync()
{
    Assert(KeyboardInputPolicy.RequiresVirtualKey(KeyboardInputPolicy.Hangul), "VK_HANGUL must not be converted to a scan-code-only event.");
    Assert(KeyboardInputPolicy.RequiresVirtualKey(KeyboardInputPolicy.Hanja), "VK_HANJA must preserve its IME virtual-key meaning.");
    Assert(!KeyboardInputPolicy.RequiresVirtualKey(0x41), "Regular letter keys should continue using scan codes.");
    return Task.CompletedTask;
}

static Task MouseBoundaryTransitionsAsync()
{
    var right = new MouseBoundaryTracker(MouseTransitionEdge.Right);
    Assert(right.TryEnter(1919, 540, 0, 0, 1920, 1080, false), "Right edge should enter remote mode.");
    Assert(right.IsRemote && right.X == 0d, "Right-edge entry should begin at the remote left edge.");
    Assert(!right.ApplyDelta(600, 0, 1080), "Moving into the remote display should stay remote.");
    Assert(right.X > 0.4 && right.X < 0.6, "Remote horizontal movement was not normalized.");
    Assert(right.ApplyDelta(-700, 0, 1080), "Moving back across the seam should leave remote mode.");

    var left = new MouseBoundaryTracker(MouseTransitionEdge.Left);
    Assert(!left.TryEnter(0, 400, 0, 0, 1920, 1080, true), "Holding at an edge must not retrigger entry.");
    Assert(left.TryEnter(0, 400, 0, 0, 1920, 1080, false), "Left edge should enter remote mode.");
    Assert(left.X == 1d, "Left-edge entry should begin at the remote right edge.");
    Assert(!left.ApplyDelta(-600, 0, 1080) && left.X > 0.4 && left.X < 0.6, "Left-edge motion must travel into the remote display.");
    Assert(left.ApplyDelta(700, 0, 1080), "Moving right across the left seam should leave remote mode.");
    return Task.CompletedTask;
}

static async Task PendingListStaysInDropAreaAsync()
{
    var xamlPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "MainWindow.xaml");
    var xaml = await File.ReadAllTextAsync(xamlPath);
    var dropStart = xaml.IndexOf("AllowDrop=\"True\"", StringComparison.Ordinal);
    var listIndex = xaml.IndexOf("ItemsSource=\"{Binding PendingTransfers}\"", StringComparison.Ordinal);
    var dropEnd = xaml.IndexOf("Command=\"{Binding ClearPendingCommand}\"", StringComparison.Ordinal);
    Assert(dropStart >= 0 && listIndex > dropStart && listIndex < dropEnd, "Pending items must render inside the file drop area.");
    Assert(xaml.Contains("Content=\"×\"", StringComparison.Ordinal), "Each pending item must have an x delete button.");
    Assert(xaml.Contains("ItemsSource=\"{Binding Activities}\"", StringComparison.Ordinal), "Activity history must include clipboard entries.");
}

static async Task FeatureNavigationUsesSvgPathsAsync()
{
    var xamlPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "MainWindow.xaml");
    var xaml = await File.ReadAllTextAsync(xamlPath);
    Assert(xaml.Contains("Title=\"{x:Static app:AppIdentity.Title}\"", StringComparison.Ordinal) && CrowLink.AppIdentity.Version.ToString(3) == "2.5.0", "The window must use the shared numeric app version.");
    Assert(CrowLink.AppIdentity.DisplayVersion == "2.5" && CrowLink.AppIdentity.Title == "CrowLink 2.5", "The user-facing version must be 2.5.");
    Assert(CrowLink.Services.Updates.UpdateService.ShouldPromptAtStartup(new(
        CrowLink.Services.Updates.UpdateCheckState.UpdateAvailable,
        new Version(1, 8, 2),
        new Version(1, 8, 3),
        "https://example.invalid/release",
        null)), "A newer release must trigger the startup update prompt.");
    Assert(!CrowLink.Services.Updates.UpdateService.ShouldPromptAtStartup(new(
        CrowLink.Services.Updates.UpdateCheckState.Current,
        new Version(1, 8, 2),
        new Version(1, 8, 2),
        "https://example.invalid/release",
        null)), "The current release must not trigger the startup update prompt.");
    Assert(CrowLink.Services.Updates.UpdateService.GetDownloadUrl(new(
        CrowLink.Services.Updates.UpdateCheckState.UpdateAvailable,
        new Version(1, 8, 2),
        new Version(1, 9, 0),
        "https://example.invalid/release",
        "https://github.com/CrowScienceLab/CrowLink/releases/download/v1.9.0/CrowLink-1.9.0-Setup-win-x64.exe")).EndsWith("-Setup-win-x64.exe", StringComparison.Ordinal),
        "Approved updates must open the shared Windows installer URL directly.");
    Assert(CrowLink.Services.Updates.UpdateService.ParseVersion("v1.8.2m") == new Version(1, 8, 2), "Legacy m tags must be parsed.");
    Assert(!CrowLink.Services.Updates.UpdateService.IsPackagedInstallation, "The desktop regression runner must use the unpackaged update channel.");
    Assert(!CrowLink.Services.Updates.UpdateService.ShouldPromptAtStartup(new(
        CrowLink.Services.Updates.UpdateCheckState.StoreManaged, new Version(1, 9, 0), new Version(2, 0, 0), "", null)),
        "Store-managed installs must not offer a standalone EXE update.");
    foreach (var unsafeUrl in new[] { "file:///C:/Windows/System32/cmd.exe", "http://github.com/CrowScienceLab/CrowLink/releases/latest", "https://github.com.evil.invalid/CrowScienceLab/CrowLink/releases/latest", "https://github.com/other/project/releases/latest", "https://user@github.com/CrowScienceLab/CrowLink/releases/latest" })
        Assert(!CrowLink.Services.Updates.UpdateService.IsTrustedReleaseUrl(unsafeUrl), "Untrusted update URL was accepted.");
    Assert(CrowLink.Services.Updates.UpdateService.IsWindowsInstallerAsset("CrowLink-1.8.2-Setup-win-x64.exe"), "The shared Windows installer must be selected.");
    Assert(!CrowLink.Services.Updates.UpdateService.IsWindowsInstallerAsset("CrowLink-1.8.2-Setup-win-arm64.exe"), "ARM-specific installers must not be selected or published.");
    Assert(xaml.Contains("Text=\"{x:Static app:AppIdentity.Title}\"", StringComparison.Ordinal), "The header must use the shared app version.");
    Assert(xaml.Contains("ConnectionStatusText", StringComparison.Ordinal), "The persistent connection-status badge is missing.");
    Assert(xaml.Contains("ItemsSource=\"{Binding Devices}\"", StringComparison.Ordinal) && xaml.Contains("<ComboBox", StringComparison.Ordinal), "Connect devices must use a pull-down menu.");
    Assert(xaml.Contains("Text=\"{Binding Name}\"", StringComparison.Ordinal), "Device pull-down must render the actual device name.");
    Assert(xaml.Contains("WindowStyle=\"None\"", StringComparison.Ordinal), "The white native frame must be replaced by the compact themed frame.");
    Assert(xaml.Contains("CaptionHeight=\"58\"", StringComparison.Ordinal), "The custom frame must expose the complete top edge as a native caption drag region.");
    Assert(xaml.Contains("WindowChrome.IsHitTestVisibleInChrome=\"True\"", StringComparison.Ordinal), "Title-bar controls must remain interactive inside the caption region.");
    Assert(xaml.Contains("DropShadowEffect Color=\"#37B7E6\"", StringComparison.Ordinal), "Navigation hover must expose the Bright Sky Blue glow effect.");
    Assert(xaml.Contains("Width=\"27\" Height=\"27\"", StringComparison.Ordinal), "Primary navigation icons must use the enlarged 27px presentation.");
    Assert(xaml.Contains("PC CONNECT / SHARE / CONTROL / MOBILE TOUCHPAD", StringComparison.Ordinal), "The product subtitle must include Mobile Touchpad.");
    Assert(xaml.Contains("OpenHelpButton_Click", StringComparison.Ordinal), "The persistent top help button is missing.");
    Assert(xaml.Contains("CrowScienceLab", StringComparison.Ordinal), "The CrowScienceLab copyright notice is missing from the main window.");
    var helpPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "HelpWindow.xaml");
    var helpXaml = await File.ReadAllTextAsync(helpPath);
    Assert(helpXaml.Contains("CONNECT · PC 연결", StringComparison.Ordinal) &&
           helpXaml.Contains("SHARE · 파일과 클립보드 공유", StringComparison.Ordinal) &&
           helpXaml.Contains("CONTROL · 마우스와 키보드 제어", StringComparison.Ordinal) &&
           helpXaml.Contains("EXPLORER · 원하는 폴더로 가져오기", StringComparison.Ordinal) &&
           helpXaml.Contains("MOBILE · 휴대폰 무선 터치패드", StringComparison.Ordinal), "Help must explain all five feature areas.");
    Assert(helpXaml.Contains("누구나 자유롭게 사용할 수 있는 무료 유틸리티", StringComparison.Ordinal), "Help must include the free-use notice.");
    Assert(xaml.Contains("DynamicResource ShellBrush", StringComparison.Ordinal) && xaml.Contains("DynamicResource SurfaceBrush", StringComparison.Ordinal), "The complete shell must participate in Bright Sky theme changes.");
    var settingsPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "SettingsWindow.xaml");
    var settingsXaml = await File.ReadAllTextAsync(settingsPath);
    Assert(settingsXaml.Contains("AutoApproveConnect", StringComparison.Ordinal) &&
           settingsXaml.Contains("AutoApproveShare", StringComparison.Ordinal) &&
           settingsXaml.Contains("AutoApproveControl", StringComparison.Ordinal) &&
           settingsXaml.Contains("AutoApproveExplorer", StringComparison.Ordinal), "All four automatic approval options must be visible in Settings.");
    Assert(settingsXaml.Contains("EnableMobileTouchpad", StringComparison.Ordinal) &&
           settingsXaml.Contains("MobileSensitivity", StringComparison.Ordinal) &&
           settingsXaml.Contains("MobileLocalNetworkOnly", StringComparison.Ordinal), "Mobile safety and sensitivity settings are missing.");
    Assert(xaml.Contains("ItemsSource=\"{Binding MonitorTopologyItems}\"", StringComparison.Ordinal), "Control must render real monitor topology items.");
    Assert(xaml.Contains("MonitorItem_MouseMove", StringComparison.Ordinal), "Monitor groups must be draggable.");
    Assert(xaml.Contains("Command=\"{Binding ShowConnectCommand}\"", StringComparison.Ordinal), "Connect navigation icon is missing.");
    Assert(xaml.Contains("Command=\"{Binding ShowExplorerCommand}\"", StringComparison.Ordinal), "Explorer navigation icon is missing.");
    Assert(xaml.Contains("휴대폰 메뉴에서 자동 시작", StringComparison.Ordinal), "Mobile page must explain automatic server startup.");
    Assert(xaml.Contains("Text=\"{Binding QrHint}\"", StringComparison.Ordinal), "Mobile QR area must never render as an unexplained blank panel.");
    var viewModelPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "MainViewModel.cs");
    var viewModelSource = await File.ReadAllTextAsync(viewModelPath);
    Assert(viewModelSource.Contains("ShowMobileCommand = new AsyncRelayCommand(ShowMobileAsync);", StringComparison.Ordinal) &&
           viewModelSource.Contains("private async Task ShowMobileAsync()", StringComparison.Ordinal) &&
           viewModelSource.Contains("await _host.MobileTouchpad.StartAsync()", StringComparison.Ordinal),
        "Mobile navigation must start the server automatically before presenting its QR code.");
    Assert(xaml.Contains("Command=\"{Binding ShowMobileCommand}\"", StringComparison.Ordinal), "Mobile navigation icon is missing.");
    Assert(xaml.Count(character => character == '<') > 20 && xaml.Contains("<Path Stroke=", StringComparison.Ordinal), "SVG path geometry icons are missing.");
    Assert(xaml.Contains("Visibility=\"{Binding ConnectVisibility}\"", StringComparison.Ordinal) &&
           xaml.Contains("Visibility=\"{Binding ExplorerVisibility}\"", StringComparison.Ordinal) &&
           xaml.Contains("Visibility=\"{Binding MobileVisibility}\"", StringComparison.Ordinal), "Feature pages are not separated by navigation.");
}

static Task MobilePointerMathAndNetworkPolicyAsync()
{
    var precise = MobilePointerMath.ScaleMovement(1, -1, 1, true);
    var fast = MobilePointerMath.ScaleMovement(30, -30, 1, true);
    Assert(Math.Abs(precise.X) < 2 && Math.Abs(precise.Y) < 2, "Slow touch movement must remain precise.");
    Assert(Math.Abs(fast.X) > 30 && Math.Abs(fast.Y) > 30, "Fast swipe must receive pointer acceleration.");
    Assert(MobilePointerMath.ScaleWheel(120, 1.5) == 180, "Mobile scroll speed was not applied.");
    Assert(MobileTouchpadService.IsPrivateOrLocal(IPAddress.Parse("192.168.1.30")), "Private IPv4 must be accepted.");
    Assert(MobileTouchpadService.IsPrivateOrLocal(IPAddress.Loopback), "Loopback must be accepted for diagnostics.");
    Assert(!MobileTouchpadService.IsPrivateOrLocal(IPAddress.Parse("8.8.8.8")), "Public IPv4 must be rejected by local-only mode.");
    return Task.CompletedTask;
}

static async Task AppInstanceAsync()
{
    var name = @"Local\CrowLink.Tests." + Guid.NewGuid().ToString("N");
    var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var primary = new AppInstance(() => restored.TrySetResult(), name);
    using var secondary = new AppInstance(() => { }, name);
    Assert(primary.IsPrimary && !secondary.IsPrimary, "Only the first application should start services");
    await restored.Task.WaitAsync(TimeSpan.FromSeconds(3));
}

static async Task PanAddressChangeAsync()
{
    var first = new MobileAddress(IPAddress.Parse("10.20.30.41"), true, true, true, 1000000);
    var second = first with { Ip = IPAddress.Parse("192.168.57.42") };
    var lan = first with { Ip = IPAddress.Parse("192.168.1.3"), IsPan = false };
    MobileAddress[] current = [first, lan];
    await using var log = new LogService();
    await using var service = new MobileTouchpadService(new AppSettings { PreferBluetoothPan = true }, log)
        { ReadAddresses = () => current };
    service.RefreshAddresses();
    Assert(service.MobileUrl == "http://10.20.30.41:45102/mobile", "Initial PAN address incorrect");
    var code = service.PairingCode;
    service.RefreshAddresses();
    Assert(code == service.PairingCode, "Stable PAN should not rotate credentials");
    current = [lan];
    service.RefreshAddresses();
    Assert(service.MobileUrl is null && service.UsePan, "Lost PAN must clear the QR without switching to LAN");
    current = [second, lan];
    service.RefreshAddresses();
    Assert(service.MobileUrl == "http://192.168.57.42:45102/mobile", "New PAN route not selected");
    current = [first];
    service.RefreshAddresses();
    Assert(service.MobileUrl == "http://10.20.30.41:45102/mobile", "Direct DHCP replacement not detected");
}

static async Task PanReleaseAsync()
{
    var id = Guid.NewGuid();
    Assert(PanSettingsDialog.IsLeave("연결 끊기", $"{id:B}_Button", id) &&
        !PanSettingsDialog.IsLeave("장치 제거", $"{id:B}_Button", id) &&
        !PanSettingsDialog.IsLeave("Disconnect", $"{Guid.NewGuid():B}_Button", id), "PAN leave must match the device");
    Assert(WindowsPanConnection.IsDisconnect(WindowsPanConnection.Normalize("장치 네트워크에서 연결 끊기(&D)")) &&
        !WindowsPanConnection.IsDisconnect("disconnect"), "Only the PAN shell command may disconnect");
    await using var log = new LogService();
    foreach (var mode in new[] { "existing", "joined", "changed", "pending", "browser", "radio", "manual" })
    {
        var pan = new MobileAddress(IPAddress.Parse("10.20.30.41"), true, true, true, 1000000);
        MobileAddress[] current = mode == "pending" ? [] : [pan];
        var leaves = 0;
        await using var service = new MobileTouchpadService(new AppSettings { MobileTouchpadPort = 0 }, log, loopbackOnly: true)
        {
            ReadAddresses = () => current,
            PanCloseGrace = TimeSpan.FromMilliseconds(50),
            LeavePan = _ => { leaves++; current = []; return Task.FromResult(PanResult.Requested); }
        };
        await service.StartAsync();
        service.SelectNetwork(true);
        if (mode is not ("existing" or "manual")) service.PanJoinRequested();
        if (mode == "manual") await service.DisconnectPanAsync();
        if (mode == "pending") { current = [pan]; service.RefreshAddresses(); }
        if (mode == "changed") current = [pan with { Ip = IPAddress.Parse("10.20.30.42") }];
        if (mode is "browser" or "radio")
        {
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            service.AutoStopped += (_, _) => stopped.TrySetResult();
            var check = service.CheckClosedBrowserAsync(CancellationToken.None);
            if (mode == "radio") current = [];
            await check;
            if (mode == "browser") await stopped.Task.WaitAsync(TimeSpan.FromSeconds(4));
            else { await Task.Delay(350); Assert(service.IsRunning, "Radio drop prevented PAN retry"); }
        }
        await Task.WhenAll(service.StopAsync(), service.StopAsync());
        Assert(leaves == (mode is "joined" or "pending" or "browser" or "manual" ? 1 : 0), $"Incorrect PAN leave for {mode}");
    }
}

static async Task PanMenuAsync()
{
    foreach (var label in new[] { "연결에 사용할 장치(&C)", "Connect &using" })
        Assert(WindowsPanConnection.IsConnectMenu(WindowsPanConnection.Normalize(label)), "Missing PAN submenu");
    foreach (var label in new[] { "액세스 지점(&A)", "액세스 포인트(&A)", "&Access point" })
        Assert(WindowsPanConnection.IsAccessPoint(WindowsPanConnection.Normalize(label)), "Missing NAP command");
    foreach (var label in new[] { "직접 연결(&D)", "Direct connection", "Disconnect", "Remove device", "Access point 2", "" })
        Assert(!WindowsPanConnection.IsAccessPoint(WindowsPanConnection.Normalize(label)), "Unsafe command accepted");

    var id = Guid.NewGuid();
    Assert(PanSettingsDialog.IsJoin("참가", $"{id:B}_Button", id), "Expected Korean PAN join action");
    Assert(!PanSettingsDialog.IsJoin("장치 제거", $"{id:B}_Button", id) &&
        !PanSettingsDialog.IsJoin("Join", $"{Guid.NewGuid():B}_Button", id), "Wrong device or command");
    Assert(PanSettingsDialog.CanConnect("액세스 지점", "연결") && PanSettingsDialog.CanConnect("Access point", "Connect") &&
        !PanSettingsDialog.CanConnect("직접 연결", "연결") && !PanSettingsDialog.CanConnect("Access point", "Disconnect") &&
        !PanSettingsDialog.CanConnect("", "연결"), "Only a confirmed access point can connect");
    var path = Path.Combine(AppContext.BaseDirectory, "pan-" + Guid.NewGuid().ToString("N"), "settings.json");
    var settings = new SettingsService(path);
    settings.Current.PreferBluetoothPan = true;
    await settings.SaveAsync();
    var saved = await new SettingsService(path).LoadAsync();
    await using var log = new LogService();
    await using var server = new MobileTouchpadService(saved, log);
    Assert(server.UsePan && !server.IsRunning, "Restore mode without overriding a stopped server");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try { await WindowsPanConnection.RequestAsync(PanAction.InspectMenu, cancelled.Token); throw new Exception("Cancelled discovery ran"); }
    catch (OperationCanceledException) { }
}

static Task MobileNetworksAsync()
{
    var wifi = new MobileAddress(IPAddress.Parse("192.168.1.20"), false, true, true, 200000000);
    var pan = new MobileAddress(IPAddress.Parse("192.168.44.2"), true, true, true, 1000000);
    Assert(MobileAddress.IsBluetooth("Bluetooth Device (Personal Area Network)") &&
        MobileAddress.IsBluetooth("블루투스 장치") && !MobileAddress.IsBluetooth("Intel Wi-Fi"), "Windows PAN classification");
    Assert(MobileAddress.Select([wifi, pan], true)!.Equals(pan.Ip), "Wi-Fi must not win in PAN mode");
    Assert(MobileAddress.Select([pan, wifi], false)!.Equals(wifi.Ip), "PAN must not appear in LAN mode");
    Assert(MobileAddress.Select([wifi], true) is null && MobileAddress.Select([pan], false) is null, "Incorrect fallback");
    Assert(MobileAddress.Select([pan with { Ip = IPAddress.Parse("169.254.2.1") }], true) is null, "PAN DHCP pending");
    return Task.CompletedTask;
}

static Task MobileQrStructureAsync()
{
    var matrix = MobileQrCode.Encode("http://192.168.1.20:45102/mobile");
    Assert(matrix.GetLength(0) == 37 && matrix.GetLength(1) == 37, "Built-in QR must use version 5 dimensions.");
    Assert(matrix[3, 3] && matrix[33, 3] && matrix[3, 33], "QR finder centers are missing.");
    Assert(!matrix[1, 1] && matrix[0, 0], "QR finder rings are malformed.");
    Assert(matrix.Cast<bool>().Count(value => value) is > 350 and < 1000, "QR dark-module density is invalid.");
    return Task.CompletedTask;
}

static async Task MobileWebServerAndPairingAsync()
{
    var probe = new TcpListener(IPAddress.Loopback, 0);
    probe.Start();
    var port = ((IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();
    var settings = new AppSettings
    {
        DeviceName = "CROW-TEST",
        MobileTouchpadPort = port,
        MobileLocalNetworkOnly = false,
        ReceiveFolder = Path.Combine(AppContext.BaseDirectory, "mobile-network-" + Guid.NewGuid().ToString("N")),
    };
    await using var log = new LogService();
    await using var service = new MobileTouchpadService(settings, log);
    service.PairingRequested += request => Task.FromResult(
        request.DeviceName == "TEST PHONE" && request.DeviceType == DeviceType.MobileBrowser);
    await service.StartAsync();

    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    service.SelectNetwork(true);
    using var panBlocked = await http.GetAsync($"http://127.0.0.1:{port}/mobile");
    Assert(!await MainViewModel.CheckMobileServerAsync($"http://127.0.0.1:{port}/mobile"), "Wrong interface cannot pass the server check");
    Assert(panBlocked.StatusCode == HttpStatusCode.Forbidden, "PAN must reject connections using non-PAN addresses");
    service.SelectNetwork(false);
    Assert(await MainViewModel.CheckMobileServerAsync($"http://127.0.0.1:{port}/mobile"), "Mobile server health endpoint must respond");
    var html = await http.GetStringAsync($"http://127.0.0.1:{port}/mobile");
    Assert(html.Contains(CrowLink.AppIdentity.Title, StringComparison.Ordinal) && html.Contains("TOUCHPAD", StringComparison.Ordinal), "Mobile web touchpad page was not served.");
    Assert(html.Contains("requestAnimationFrame", StringComparison.Ordinal), "Mobile move coalescing is missing.");
    Assert(!html.Contains("__LIFECYCLE_SCRIPT__", StringComparison.Ordinal) && !html.Contains("__CROWLINK_VERSION__", StringComparison.Ordinal), "Mobile template modules were not expanded.");
    Assert(html.Contains("inputmode=\"numeric\"", StringComparison.Ordinal) &&
           html.IndexOf("<section id=\"pair\"", StringComparison.Ordinal) > html.IndexOf("</main>", StringComparison.Ordinal),
        "Pairing input must be outside the gesture pad so one tap can focus it.");
    Assert(html.Contains("requestFullscreen", StringComparison.Ordinal) && html.Contains("id=\"penMode\"", StringComparison.Ordinal) &&
           html.Contains("type:'settings'", StringComparison.Ordinal) && html.Contains("type:'pen'", StringComparison.Ordinal),
        "Fullscreen, pen mode, or mobile session controls are missing.");

    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    using (var crossOriginSocket = new ClientWebSocket())
    {
        crossOriginSocket.Options.SetRequestHeader("Origin", "http://untrusted.invalid");
        var blocked = false;
        try { await crossOriginSocket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), timeout.Token); }
        catch (WebSocketException) { blocked = true; }
        Assert(blocked && !service.HasActiveSession, "Cross-origin mobile WebSocket was accepted.");
    }
    using (var rejectedSocket = new ClientWebSocket())
    {
        await rejectedSocket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), timeout.Token);
        var incorrectCode = service.PairingCode == "000000" ? "000001" : "000000";
        var rejectedHello = JsonSerializer.SerializeToUtf8Bytes(new { type = "hello", code = incorrectCode, name = "UNKNOWN PHONE" });
        await rejectedSocket.SendAsync(rejectedHello, WebSocketMessageType.Text, true, timeout.Token);
        var rejectedBuffer = new byte[2048];
        var rejectedResponse = await rejectedSocket.ReceiveAsync(rejectedBuffer, timeout.Token);
        var rejectedText = Encoding.UTF8.GetString(rejectedBuffer, 0, rejectedResponse.Count);
        Assert(rejectedText.Contains("\"type\":\"error\"", StringComparison.Ordinal), "Incorrect mobile pairing code was not rejected.");
    }

    using var socket = new ClientWebSocket();
    socket.Options.SetRequestHeader("Origin", $"http://127.0.0.1:{port}");
    await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), timeout.Token);
    var hello = JsonSerializer.SerializeToUtf8Bytes(new { type = "hello", code = service.PairingCode, name = "TEST PHONE" });
    await socket.SendAsync(hello, WebSocketMessageType.Text, true, timeout.Token);
    var responseBuffer = new byte[2048];
    var response = await socket.ReceiveAsync(responseBuffer, timeout.Token);
    var responseText = Encoding.UTF8.GetString(responseBuffer, 0, response.Count);
    Assert(responseText.Contains("\"type\":\"paired\"", StringComparison.Ordinal), "Approved mobile client did not receive a session.");
    Assert(responseText.Contains("\"monitors\"", StringComparison.Ordinal) && responseText.Contains("\"sensitivity\"", StringComparison.Ordinal),
        "Approved mobile client did not receive monitor and sensitivity settings.");
    Assert(service.HasActiveSession && service.Session?.DeviceName == "TEST PHONE", "Approved mobile session was not registered.");
    await Regression181.CheckMobileExchangeAsync(service, socket, timeout.Token);
    service.SelectNetwork(true);
    Assert(!service.UsePan, "Active session must prevent switching networks");
    await MobileChatRegression.NetworkAsync(service, socket, timeout.Token);
    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "test complete", timeout.Token);
    for (var attempt = 0; attempt < 40 && service.IsRunning; attempt++)
    {
        await Task.Delay(50);
    }

    Assert(!service.IsRunning && !settings.EnableMobileTouchpad, "Mobile server must remain stopped after the phone disconnects.");
}

static async Task PerMonitorDpiManifestAsync()
{
    var manifestPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "app.manifest");
    var manifest = await File.ReadAllTextAsync(manifestPath);
    Assert(manifest.Contains("PerMonitorV2,PerMonitor", StringComparison.Ordinal), "The app must opt into Per-Monitor V2 DPI awareness.");
    Assert(manifest.Contains("asInvoker", StringComparison.Ordinal), "DPI support must not require elevation.");
}

static Task TransferItemRendersInWpfAsync()
{
    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var thread = new Thread(() =>
    {
        CrowLink.App? application = null;
        AppHost? host = null;
        MainWindow? window = null;
        var testSettingsPath = Path.Combine(Path.GetTempPath(), $"crowlink-wpf-{Guid.NewGuid():N}", "settings.json");
        try
        {
            AppContext.SetSwitch("CrowLink.DisableGlobalExceptionDialogs", true);
            AppContext.SetSwitch("CrowLink.DisableStartup", true);
            application = new CrowLink.App();
            application.InitializeComponent();
            host = AppHost.CreateAsync(settingsPath: testSettingsPath).GetAwaiter().GetResult();
            host.Theme.Apply(ThemeService.SkyTheme);
            var skyPage = (SolidColorBrush)application.Resources["PageBrush"];
            Assert(skyPage.Color == Color.FromRgb(0xDF, 0xF6, 0xFF), "Bright Sky Blue palette did not apply.");
            var viewModel = new MainViewModel(host);
            var queuedFile = Path.Combine(Path.GetTempPath(), $"crowlink-queue-{Guid.NewGuid():N}.txt");
            File.WriteAllText(queuedFile, "queue test");
            viewModel.QueueDroppedPathsAsync([queuedFile, queuedFile]).GetAwaiter().GetResult();
            Assert(viewModel.PendingTransfers.Count == 1, "A drop must create one deduplicated pending item.");
            Assert(viewModel.Transfers.Count == 0, "Dropping a file must not begin a transfer.");
            Assert(viewModel.SendQueueButtonText == "전송 시작 (1)", "Pending send button count mismatch.");
            var renderedTransfer = new TransferItem(Guid.NewGuid(), "render-test.bin", false)
            {
                TotalBytes = 100,
                TransferredBytes = 72,
                Status = TransferStatus.Transferring,
            };
            viewModel.Transfers.Add(renderedTransfer);
            viewModel.Activities.Add(renderedTransfer);
            viewModel.Activities.Add(new ClipboardHistoryItem(
                DateTimeOffset.Now,
                "텍스트 클립보드",
                "TEST-PC",
                "전송 요청"));

            window = new MainWindow(viewModel)
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowState = System.Windows.WindowState.Minimized,
            };
            window.Show();
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            host.Theme.Apply(ThemeService.SkyTheme);
            var guide = new BluetoothGuideWindow { Owner = window, ShowActivated = false };
            guide.Show();
            void ClickGuide(string name) => ((Button)guide.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ClickGuide("Next");
            ClickGuide("Back");
            ClickGuide("Switch");
            Assert(((FrameworkElement)guide.FindName("Help")).Visibility == Visibility.Visible, "PAN help missing");
            ClickGuide("Next");
            for (var step = 0; step < 3; step++) ClickGuide("Next");
            Assert(Equals(((Button)guide.FindName("Next")).Content, "블루투스 연결 시작"), "Wizard must reach QR step");
            guide.Close();
            Assert(window.IsLoaded, "MainWindow did not load with a transfer item.");
            var buttons = FindVisualChildren<Button>(window).ToArray();
            Assert(buttons.Any(button => Equals(button.Content, "연결 끊기")), "Disconnect button was not rendered.");
            var windowBackground = (SolidColorBrush)window.Background;
            Assert(windowBackground.Color == Color.FromRgb(0xDF, 0xF6, 0xFF), $"The 1.5 shell must use the Bright Sky Blue page color, actual {windowBackground.Color}.");

            viewModel.ShowShareCommand.Execute(null);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            buttons = FindVisualChildren<Button>(window).ToArray();
            var cancelButton = buttons.FirstOrDefault(button => Equals(button.Content, "취소"));
            Assert(cancelButton?.Visibility == Visibility.Visible, "Active outgoing transfer cancel button was not visible.");
            Assert(buttons.Any(button => Equals(button.Content, "×")), "Pending-item x delete button was not rendered.");
            var texts = FindVisualChildren<TextBlock>(window).Select(item => item.Text).ToArray();
            Assert(texts.Contains("텍스트 클립보드"), "Clipboard history item was not rendered.");

            viewModel.ShowControlCommand.Execute(null);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            texts = FindVisualChildren<TextBlock>(window).Select(item => item.Text).ToArray();
            Assert(texts.Contains("Monitor topology"), "Monitor layout UI was not rendered.");
            Assert(texts.Any(text => text.Contains("키보드·단축키 포함", StringComparison.Ordinal)), "Keyboard-sharing UI was not rendered.");
            Assert(viewModel.MonitorTopologyItems.Count == host.RemoteMouse.LocalMonitor.MonitorCount, "Each local Windows monitor must render as a topology rectangle.");
            var topologyGroup = viewModel.MonitorTopologyItems[0].GroupKey;
            var topologyGroupItems = viewModel.MonitorTopologyItems.Where(item => item.GroupKey == topologyGroup).ToArray();
            var originalLeft = topologyGroupItems.Select(item => item.Left).ToArray();
            viewModel.MoveMonitorGroup(topologyGroup, 18, 0);
            Assert(topologyGroupItems.Select((item, index) => Math.Abs(item.Left - originalLeft[index] - 18) < 0.1).All(result => result), "Dragging one monitor must move the entire PC monitor group.");
            viewModel.MoveMonitorGroup(topologyGroup, -18, 0);
            var comboBoxes = FindVisualChildren<ComboBox>(window).ToArray();
            Assert(comboBoxes.Length > 0 && comboBoxes.All(combo => combo.Template is not null), "Dark pull-down templates were not applied.");

            viewModel.ShowExplorerCommand.Execute(null);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            texts = FindVisualChildren<TextBlock>(window).Select(item => item.Text).ToArray();
            Assert(texts.Contains("Quick · 신속 전송"), "Quick feature page was not rendered.");
            typeof(MainViewModel).GetProperty(nameof(MainViewModel.SelectedSection))!
                .SetValue(viewModel, "Mobile");
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            texts = FindVisualChildren<TextBlock>(window).Select(item => item.Text).ToArray();
            Assert(texts.Contains("휴대폰 연결") && texts.Contains("6자리 연결 코드"), "Mobile Touchpad feature page was not rendered.");
            var radios = FindVisualChildren<RadioButton>(window).Where(r => r.GroupName == "MobileNetwork").ToArray();
            Assert(radios.Length == 2 && radios[0].IsChecked == true, "LAN should be selected initially");
            Assert(radios[1].Command == viewModel.RefreshNetworkCommand, "Repeated PAN clicks must trigger a refresh");
            radios[1].IsChecked = true;
            window.UpdateLayout();
            Assert(!string.IsNullOrEmpty(viewModel.QrHint), "Missing QR status");
            Assert(viewModel.MobileAuthState == "휴대폰 미연결" && viewModel.MobileNetworkState == "모바일 서버 꺼짐", "Incorrect PAN state on idle server");
            Assert(viewModel.PanHelpVisibility == Visibility.Visible && host.Settings.Current.PreferBluetoothPan, "PAN preference or settings shortcut missing");
            Assert(viewModel.IsPanSelected && !viewModel.IsLanSelected, "PAN selector not bound");
            radios[0].IsChecked = true;
            Assert(viewModel.IsLanSelected, "LAN selector not bound");
            ((TabControl)window.FindName("MobileTabs")).SelectedIndex = 1;
            host.Settings.Current.ReceiveFolder = Path.Combine(Path.GetDirectoryName(testSettingsPath)!, "chat");
            var uiChatSession = Guid.NewGuid();
            Task.Run(async () =>
            {
                await host.MobileTouchpad.Chat.BeginAsync(uiChatSession, _ => Task.CompletedTask);
                await host.MobileTouchpad.Chat.HandleAsync(JsonSerializer.SerializeToElement(new { type = "chatText", id = Guid.NewGuid(), text = "링크 검증" }), uiChatSession);
            }).GetAwaiter().GetResult();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var chatView = (MobileChatView)((ContentControl)window.FindName("MobileChatHost")).Content;
            var chatLinks = FindVisualChildren<TextBlock>(chatView).SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>()).ToArray();
            Assert(chatLinks.Length >= 1, "Completed chat must render copy/download hyperlinks.");
            Assert(typeof(MobileChatView).GetMethod("Row", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(chatView, [chatLinks[0]]) is not null, "Hyperlink must resolve its message data context.");
            var slimButtons = FindVisualChildren<Button>(chatView).Where(b => new[] { "붙여넣기", "파일 첨부", "전송", "초안 비우기", "다운로드 폴더 열기" }.Contains(b.Content?.ToString())).ToArray();
            Assert(slimButtons.Length == 5 && slimButtons.All(b => b.Height <= 22 && b.FontSize <= 10), "Chat toolbar buttons must remain compact.");
            host.MobileTouchpad.Chat.EndAsync().GetAwaiter().GetResult();
            var localMonitor = host.RemoteMouse.LocalMonitor;
            Assert(localMonitor.Monitors.Count == localMonitor.MonitorCount, "Monitor descriptors did not match the monitor count.");
            Assert(localMonitor.Monitors.All(monitor => monitor.DpiX >= 96 && monitor.DpiY >= 96), "Monitor DPI metadata was invalid.");
            host.Theme.Apply(ThemeService.CrowTheme);
            viewModel.OpenWirelessCommand.Execute(null);
            var wirelessWindow = application.Windows.OfType<WirelessWindow>().Single();
            wirelessWindow.UpdateLayout();
            wirelessWindow.WindowState = WindowState.Minimized;
            for (var click = 0; click < 5; click++) viewModel.OpenWirelessCommand.Execute(null);
            Assert(application.Windows.OfType<WirelessWindow>().Single() == wirelessWindow, "Repeated connection clicks must reuse one window.");
            Assert(wirelessWindow.WindowState == WindowState.Normal, "Existing connection window must be restored.");
            Assert(FindVisualChildren<Button>(wirelessWindow).Any(b => b.Content?.ToString() == "주소로 연결"), "Wireless connection controls were not rendered.");
            wirelessWindow.Close();
            viewModel.OpenWirelessCommand.Execute(null);
            var reopened = application.Windows.OfType<WirelessWindow>().Single();
            Assert(reopened != wirelessWindow, "Closed connection window must be recreatable.");
            reopened.Close();
            var crowPage = (SolidColorBrush)application.Resources["PageBrush"];
            Assert(crowPage.Color == Color.FromRgb(0x05, 0x06, 0x08), "Crow black palette did not apply.");
            File.Delete(queuedFile);
            Regression18.CheckInk(host);
            Regression181.CheckSelection(host);
            completion.SetResult();
        }
        catch (Exception exception)
        {
            completion.SetException(exception);
        }
        finally
        {
            window?.Close();
            if (host is not null)
            {
                host.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            application?.Shutdown();
        }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    return completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
}

static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
{
    for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
    {
        var child = VisualTreeHelper.GetChild(parent, index);
        if (child is T match)
        {
            yield return match;
        }

        foreach (var descendant in FindVisualChildren<T>(child))
        {
            yield return descendant;
        }
    }
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void AssertThrows<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static async Task AssertThrowsAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
