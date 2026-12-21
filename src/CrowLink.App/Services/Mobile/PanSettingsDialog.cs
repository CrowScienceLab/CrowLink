using System.Diagnostics;
using System.Windows.Automation;
using static System.Windows.Automation.TreeScope;

namespace CrowLink.Services.Mobile;

// Windows 11 can expose only PANU in the legacy menu. Settings queries the
// phone for current roles. Never use screen coordinates or generic button clicks.
internal static class PanSettingsDialog
{
    internal const string SettingsUri = "ms-settings:connecteddevices";

    internal static bool IsJoin(string action, string buttonId, Guid id) =>
        action is "참가" or "가입" or "Join" &&
        string.Equals(buttonId, $"{id:B}_Button", StringComparison.OrdinalIgnoreCase);

    internal static bool IsLeave(string action, string buttonId, Guid id) =>
        action is "PAN 연결 끊기" or "연결 끊기" or "Disconnect PAN" or "Disconnect" or "Leave" or "나가기" &&
        string.Equals(buttonId, $"{id:B}_Button", StringComparison.OrdinalIgnoreCase);

    internal static bool CanConnect(string role, string action) =>
        action is "연결" or "Connect" && WindowsPanConnection.IsAccessPoint(WindowsPanConnection.Normalize(role));

    private static AutomationElement? ById(AutomationElement root, string id) =>
        root.FindFirst(Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id, PropertyConditionFlags.IgnoreCase));

    private static AutomationElement? SettingsWindow()
    {
        foreach (var process in Process.GetProcessesByName("SystemSettings"))
        {
            using (process)
            {
                var condition = new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id);
                foreach (AutomationElement window in AutomationElement.RootElement.FindAll(Children, Condition.TrueCondition))
                {
                    if (window.Current.ClassName != "ApplicationFrameWindow" && window.Current.ProcessId != process.Id) continue;
                    var settings = window.FindFirst(Children, condition);
                    if (settings != null && ById(settings, "SystemSettings_Devices_OtherDeviceList_SettingsListItemsRepeater") != null)
                        return settings;
                    if (window.Current.ProcessId == process.Id && ById(window, "SystemSettings_Devices_OtherDeviceList_SettingsListItemsRepeater") != null)
                        return window;
                }
            }
        }
        return null;
    }

    private static AutomationElement? WaitFor(Func<AutomationElement?> query, int seconds, CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            token.ThrowIfCancellationRequested();
            var found = query();
            if (found != null) return found;
            if (token.WaitHandle.WaitOne(350)) token.ThrowIfCancellationRequested();
        }
        return null;
    }

    internal static PanResult Run(Guid id, string phoneName, PanAction action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Process.Start(new ProcessStartInfo(SettingsUri) { UseShellExecute = true })?.Dispose();
        var settings = WaitFor(SettingsWindow, 8, token);
        if (settings == null) return PanResult.Unavailable;
        var list = ById(settings, "SystemSettings_Devices_OtherDeviceList_SettingsListItemsRepeater")!;
        var text = WaitFor(() => list.FindFirst(Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
            new PropertyCondition(AutomationElement.NameProperty, phoneName))), 5, token);
        if (text == null) return PanResult.Unavailable;
        var walker = TreeWalker.ControlViewWalker;
        var row = walker.GetParent(text);
        while (row != null && row.Current.ControlType != ControlType.Group && row.Current.ControlType != ControlType.List)
            row = walker.GetParent(row);
        if (row?.Current.ControlType != ControlType.Group) return PanResult.Unavailable;
        var expander = ById(row, "EntityItemButton");
        if (expander?.Current.ClassName != "ExpanderToggleButton") return PanResult.Unavailable;
        var pattern = (ExpandCollapsePattern)expander.GetCurrentPattern(ExpandCollapsePattern.Pattern);
        token.ThrowIfCancellationRequested();
        if (pattern.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) pattern.Expand();

        var join = WaitFor(() =>
        {
            foreach (AutomationElement group in row.FindAll(Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group)))
            {
                if (!group.Current.Name.Contains("PAN", StringComparison.OrdinalIgnoreCase)) continue;
                var button = ById(group, $"{id:B}_Button");
                if (button == null) continue;
                var state = button.Current;
                if (action == PanAction.Disconnect ? IsLeave(state.Name, state.AutomationId, id)
                    : IsJoin(state.Name, state.AutomationId, id)) return button;
            }
            return null;
        }, 4, token);
        if (join == null || !join.Current.IsEnabled) return PanResult.Unavailable;
        token.ThrowIfCancellationRequested();
        if (action == PanAction.InspectSettings) return PanResult.Ready;
        ((InvokePattern)join.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        if (action == PanAction.Disconnect) return PanResult.Requested;
        var title = WaitFor(() => ById(settings, $"{id:B}_BtPanDropdownTitle"), 5, token);
        if (title == null) return PanResult.Unavailable;
        var popup = walker.GetParent(walker.GetParent(title));
        if (popup?.Current.ClassName != "Popup" || popup.Current.ProcessId != settings.Current.ProcessId)
            return PanResult.Unavailable;

        var connect = WaitFor(() =>
        {
            if (ById(popup, $"{id:B}_BtPanErrorText") is { } error) return error;
            var button = ById(popup, "PrimaryButton");
            return button?.Current.IsEnabled == true ? button : null;
        }, 45, token);
        if (connect == null || connect.Current.AutomationId != "PrimaryButton")
        {
            // Only dismiss the failed PAN query we opened for this specific phone.
            var cancel = ById(popup, "SecondaryButton");
            if (cancel?.Current.Name is "취소" or "Cancel" && ById(popup, $"{id:B}_BtPanDropdownTitle") != null)
            {
                token.ThrowIfCancellationRequested();
                ((InvokePattern)cancel.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            }
            return PanResult.PhoneOffline;
        }
        var box = ById(popup, $"{id:B}_ComboBox");
        if (box == null) return PanResult.Unavailable;
        string Role()
        {
            if (box.TryGetCurrentPattern(SelectionPattern.Pattern, out var selection) &&
                ((SelectionPattern)selection).Current.GetSelection() is [var option]) return option.Current.Name;
            return box.TryGetCurrentPattern(ValuePattern.Pattern, out var value) ? ((ValuePattern)value).Current.Value : "";
        }
        if (!CanConnect(Role(), connect.Current.Name) && box.Current.IsEnabled)
        {
            var choices = (ExpandCollapsePattern)box.GetCurrentPattern(ExpandCollapsePattern.Pattern);
            token.ThrowIfCancellationRequested();
            choices.Expand();
            var access = WaitFor(() => box.FindAll(Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
                .Cast<AutomationElement>().FirstOrDefault(option => WindowsPanConnection.IsAccessPoint(
                    WindowsPanConnection.Normalize(option.Current.Name))), 2, token);
            token.ThrowIfCancellationRequested();
            if (access == null) { choices.Collapse(); return PanResult.DirectOnly; }
            ((SelectionItemPattern)access.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        }
        if (!CanConnect(Role(), connect.Current.Name) || !connect.Current.IsEnabled) return PanResult.Unavailable;
        token.ThrowIfCancellationRequested();
        ((InvokePattern)connect.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        return PanResult.Requested;
    }
}
