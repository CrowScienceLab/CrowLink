using System.Runtime.InteropServices;
using System.Text;

namespace CrowLink.Services.Mobile;

internal enum PanAction { InspectMenu, InspectSettings, Connect, Disconnect }
internal enum PanResult { NoPhone, MultiplePhones, Unavailable, DirectOnly, Ready, Requested, PhoneOffline, Failed }

// Windows exposes the phone's PAN actions through Devices and Printers.
// Query and invoke on the same STA and menu instance. Never reuse command IDs.
internal static class WindowsPanConnection
{
    private const string Devices = "shell:::{A8A91A66-3A7D-4424-8D24-04E180695C7A}";
    private static readonly Guid ShellUi = new("3981e225-f559-11d3-8e3a-00c04f6837d5");

    internal static Task<PanResult> RequestAsync(PanAction action, CancellationToken token, Action? onJoined = null)
    {
        if (token.IsCancellationRequested) return Task.FromCanceled<PanResult>(token);
        var result = new TaskCompletionSource<PanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                var outcome = FindPhone(action, token);
                // DHCP can update the UI and cancel the wait before the command returns.
                if (action == PanAction.Connect && outcome == PanResult.Requested) onJoined?.Invoke();
                result.TrySetResult(outcome);
            }
            catch (OperationCanceledException) { result.TrySetCanceled(token); }
            catch (Exception) { result.TrySetResult(PanResult.Failed); }
        }) { IsBackground = true, Name = "CrowLink PAN" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return result.Task;
    }

    private static PanResult FindPhone(PanAction action, CancellationToken token)
    {
        var objects = new Stack<object>();
        dynamic Own(object value) { objects.Push(value); return value; }
        try
        {
            dynamic shell = Own(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!);
            dynamic folder = Own(shell.NameSpace(Devices));
            dynamic items = Own(folder.Items());
            object? phone = null;
            int count = items.Count;
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                dynamic item = Own(items.Item(i));
                if (item.ExtendedProperty("System.Devices.Paired") is not true ||
                    item.ExtendedProperty("System.Devices.CategoryIds") is not string[] categories ||
                    !categories.Contains("Communication.Phone")) continue;
                if (phone != null) return PanResult.MultiplePhones;
                phone = item;
            }
            if (phone is null) return PanResult.NoPhone;
            var result = WithMenu(phone, action, token);
            if (action == PanAction.InspectMenu || result is not (PanResult.DirectOnly or PanResult.Unavailable) ||
                !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return result;

            dynamic device = phone;
            string name = device.Name;
            string? container = device.ExtendedProperty("System.Devices.ContainerId") as string;
            if (!Guid.TryParse(container, out Guid id) || id == Guid.Empty || string.IsNullOrWhiteSpace(name)) return result;
            return Task.Run(() => PanSettingsDialog.Run(id, name, action, token), token).GetAwaiter().GetResult();
        }
        finally
        {
            foreach (var obj in objects)
                if (Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }
    }

    private static PanResult WithMenu(object phone, PanAction action, CancellationToken token)
    {
        SHGetIDListFromObject(phone, out var pidl);
        IShellItem item;
        try { SHCreateItemFromIDList(pidl, typeof(IShellItem).GUID, out item); }
        finally { Marshal.FreeCoTaskMem(pidl); }
        try
        {
            item.BindToHandler(0, ShellUi, typeof(IContextMenu).GUID, out var context);
            var menu = CreatePopupMenu();
            try
            {
                if (menu == 0) return PanResult.Failed;
                int count = context.QueryContextMenu(menu, 0, 1, 0x7fff, 0);
                Marshal.ThrowExceptionForHR(count);
                for (int i = 0; i < GetMenuItemCount(menu); i++)
                {
                    if (action == PanAction.Disconnect)
                    {
                        if (IsDisconnect(Label(menu, i))) return Invoke(context, menu, i, count, token);
                        continue;
                    }
                    var sub = GetSubMenu(menu, i);
                    if (sub == 0 || !IsConnectMenu(Label(menu, i))) continue;
                    if (context is IContextMenu2 dynamicMenu)
                        dynamicMenu.HandleMenuMsg(0x117, sub, i); // WM_INITMENUPOPUP
                    var status = PanResult.Unavailable;
                    for (int j = 0; j < GetMenuItemCount(sub); j++)
                    {
                        var label = Label(sub, j);
                        if (label is "직접연결" or "directconnection") status = PanResult.DirectOnly;
                        if (!IsAccessPoint(label)) continue;
                        return action == PanAction.Connect ? Invoke(context, sub, j, count, token) : PanResult.Ready;
                    }
                    return status;
                }
                return PanResult.Unavailable;
            }
            finally
            {
                if (menu != 0) DestroyMenu(menu);
                Marshal.ReleaseComObject(context);
            }
        }
        finally { Marshal.ReleaseComObject(item); }
    }

    private static PanResult Invoke(IContextMenu context, nint menu, int index, int count, CancellationToken token)
    {
        uint id = GetMenuItemID(menu, index);
        if (id == 0 || id > (count & 0xffff) || (GetMenuState(menu, (uint)index, 0x400) & 3) != 0)
            return PanResult.Unavailable;
        token.ThrowIfCancellationRequested();
        var info = new InvokeInfo { Size = Marshal.SizeOf<InvokeInfo>(), Mask = 0x400,
            Verb = (nint)(id - 1), Show = 1 };
        context.InvokeCommand(ref info);
        return PanResult.Requested;
    }

    internal static bool IsDisconnect(string label) =>
        label is "장치네트워크에서연결끊기" or "disconnectfromthedevicenetwork" or "disconnectfromdevicenetwork";

    internal static string Normalize(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\(&[A-Za-z]\)|[&\s]", "").ToLowerInvariant();
    internal static bool IsConnectMenu(string label) => label is "연결에사용할장치" or "connectusing";
    internal static bool IsAccessPoint(string label) => label is "액세스지점" or "액세스포인트" or "accesspoint";
    private static string Label(nint menu, int index)
    {
        var text = new StringBuilder(256);
        GetMenuString(menu, (uint)index, text, text.Capacity, 0x400);
        return Normalize(text.ToString());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InvokeInfo
    {
        public int Size, Mask;
        public nint Window, Verb, Parameters, Directory;
        public int Show, HotKey;
        public nint Icon;
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem { void BindToHandler(nint bc, in Guid handler, in Guid id, out IContextMenu menu); }
    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        void InvokeCommand(ref InvokeInfo info);
    }
    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        void Query(); void Invoke(); void GetString();
        [PreserveSig] int HandleMenuMsg(uint msg, nint wp, nint lp);
    }
    [DllImport("shell32.dll", PreserveSig = false)] private static extern void SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object obj, out nint list);
    [DllImport("shell32.dll", PreserveSig = false)] private static extern void SHCreateItemFromIDList(nint list, in Guid id, out IShellItem item);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint handle);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint handle, int pos);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMenuString(nint handle, uint pos, StringBuilder s, int max, uint flags);
    [DllImport("user32.dll")] private static extern uint GetMenuItemID(nint handle, int pos);
    [DllImport("user32.dll")] private static extern uint GetMenuState(nint handle, uint pos, uint flags);
}
