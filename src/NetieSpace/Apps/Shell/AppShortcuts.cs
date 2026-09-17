using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Interop;
using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// Start Menu entries for Netie PDF, Netie Image and Netie Video, each carrying its own
/// AppUserModelID so Windows treats it as its own app: separate taskbar button, and a pin that
/// relaunches that app rather than the Quick Look tray.
/// Additive only - no file association and no UserChoice default is touched.
/// WScript.Shell cannot write System.AppUserModel.ID, which is why this is COM.
/// </summary>
public static class AppShortcuts
{
    private static string IconDirectory =>
        IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetieSpace", "apps");

    private static string StartMenuDirectory =>
        IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Netie");

    public static string ShortcutPath(AppBrand brand) => IoPath.Combine(StartMenuDirectory, brand.Name + ".lnk");

    public static bool RegisterAll(out string message)
    {
        try
        {
            var exe = Environment.ProcessPath ?? IoPath.Combine(AppContext.BaseDirectory, "NetieSpace.exe");
            IoDirectory.CreateDirectory(StartMenuDirectory);
            var made = new List<string>();
            foreach (var brand in AppBrand.All)
            {
                var icon = AppIcons.WriteIco(brand, IconDirectory);
                Create(ShortcutPath(brand), exe, $"--app {AppHost.ArgFor(brand.App)}", brand.Name, icon, brand.Aumid);
                made.Add(brand.Name);
            }
            message = $"Start Menu: {string.Join(", ", made)} (no file defaults changed).";
            AppLogger.Info(message);
            return true;
        }
        catch (Exception ex)
        {
            message = ex.GetBaseException().Message;
            AppLogger.Error(ex, "Register apps");
            return false;
        }
    }

    public static bool UnregisterAll(out string message)
    {
        try
        {
            var removed = new List<string>();
            foreach (var brand in AppBrand.All)
            {
                var path = ShortcutPath(brand);
                if (IoFile.Exists(path))
                {
                    IoFile.Delete(path);
                    removed.Add(brand.Name);
                }
                var icon = IoPath.Combine(IconDirectory, brand.Aumid + ".ico");
                if (IoFile.Exists(icon))
                    IoFile.Delete(icon);
            }
            if (IoDirectory.Exists(StartMenuDirectory) && IoDirectory.GetFileSystemEntries(StartMenuDirectory).Length == 0)
                IoDirectory.Delete(StartMenuDirectory);
            message = removed.Count == 0 ? "Nothing to remove." : $"Removed: {string.Join(", ", removed)}.";
            AppLogger.Info(message);
            return true;
        }
        catch (Exception ex)
        {
            message = ex.GetBaseException().Message;
            AppLogger.Error(ex, "Unregister apps");
            return false;
        }
    }

    private static void Create(string linkPath, string target, string arguments, string description, string iconPath, string aumid)
    {
        var link = (IShellLinkW)new CShellLink();
        link.SetPath(target);
        link.SetArguments(arguments);
        link.SetDescription(description);
        link.SetWorkingDirectory(IoPath.GetDirectoryName(target) ?? AppContext.BaseDirectory);
        link.SetIconLocation(iconPath, 0);

        var store = (IPropertyStore)link;
        SetString(store, PropertyKeys.AppUserModelId, aumid);
        store.Commit();

        ((IPersistFile)link).Save(linkPath, true);
        Marshal.ReleaseComObject(link);
    }

    /// <summary>
    /// Gives this window the app's identity, so a taskbar pin made from the running window
    /// relaunches the same app with the same argv instead of the Quick Look tray.
    /// </summary>
    public static void ApplyWindowIdentity(Window window, AppBrand brand)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store is null)
                return;

            var exe = Environment.ProcessPath ?? IoPath.Combine(AppContext.BaseDirectory, "NetieSpace.exe");
            var icon = IoPath.Combine(IconDirectory, brand.Aumid + ".ico");
            if (!IoFile.Exists(icon))
                icon = AppIcons.WriteIco(brand, IconDirectory);

            SetString(store, PropertyKeys.AppUserModelId, brand.Aumid);
            SetString(store, PropertyKeys.RelaunchCommand, $"\"{exe}\" --app {AppHost.ArgFor(brand.App)}");
            SetString(store, PropertyKeys.RelaunchDisplayNameResource, brand.Name);
            SetString(store, PropertyKeys.RelaunchIconResource, icon + ",0");
            store.Commit();
            Marshal.ReleaseComObject(store);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Window identity: {ex.Message}");
        }
    }

    private static void SetString(IPropertyStore store, PropertyKey key, string value)
    {
        var variant = new PropVariant { VarType = 31 /* VT_LPWSTR */, Pointer = Marshal.StringToCoTaskMemUni(value) };
        try
        {
            store.SetValue(ref key, ref variant);
        }
        finally
        {
            PropVariantClear(ref variant);
        }
    }

    private static class PropertyKeys
    {
        private static readonly Guid AppUserModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        public static PropertyKey AppUserModelId => new(AppUserModel, 5);
        public static PropertyKey RelaunchCommand => new(AppUserModel, 2);
        public static PropertyKey RelaunchIconResource => new(AppUserModel, 3);
        public static PropertyKey RelaunchDisplayNameResource => new(AppUserModel, 4);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        private Guid _formatId;
        private uint _propertyId;

        public PropertyKey(Guid formatId, uint propertyId)
        {
            _formatId = formatId;
            _propertyId = propertyId;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort VarType;
        private ushort _reserved1;
        private ushort _reserved2;
        private ushort _reserved3;
        public IntPtr Pointer;
        private IntPtr _pointer2;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class CShellLink
    {
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int maxPath, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int maxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int maxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int maxArgs);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder iconPath, int iconPathLength, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pathRel, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }
}
