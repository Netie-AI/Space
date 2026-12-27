using System.Runtime.InteropServices;
using System.Text;

namespace NetieSpace.Helpers;

internal static class Win32Api
{
    public const int WhKeyboardLl = 13;
    public const int WmKeydown = 0x0100;
    public const int WmSyskeydown = 0x0104;
    public const int VkSpace = 0x20;
    public const int VkLeft = 0x25;
    public const int VkUp = 0x26;
    public const int VkRight = 0x27;
    public const int VkDown = 0x28;
    public const int VkEscape = 0x1B;
    public const int VkHome = 0x24;
    public const int VkEnd = 0x23;
    public const uint GaRoot = 2;
    public const uint GaParent = 1;

    public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    // Taskbar identity for the Netie app processes (Apps/Shell). HRESULT: 0 = S_OK.
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    public const uint AttachParentProcess = 0xFFFFFFFF;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachConsole(uint dwProcessId);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetCurrentProcessExplicitAppUserModelID(
        [MarshalAs(UnmanagedType.LPWStr)] out string appId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [StructLayout(LayoutKind.Sequential)]
    public struct Msg
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    public const uint WmQuit = 0x0012;

    [DllImport("user32.dll")]
    public static extern int GetMessage(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public static readonly IntPtr HwndTopmost = new(-1);
    public const uint SwpNomove = 0x0002;
    public const uint SwpNosize = 0x0001;
    public const uint SwpNoactivate = 0x0010;
    public const int GwlExstyle = -20;
    public const int WsExTopmost = 0x00000008;
    public const int WmWindowposchanged = 0x0047;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    /// <summary>
    /// Ctrl as the user holds it right now. WPF's Keyboard.Modifiers only tracks keys sent to this app's
    /// thread, so over a peek that was opened without taking focus it never sees Ctrl.
    /// </summary>
    public static bool IsCtrlDown() => (GetAsyncKeyState(0x11) & 0x8000) != 0;

    /// <summary>Keep HWND_TOPMOST without stealing focus (acrylic/WebView2 often drops it).</summary>
    public static void EnsureTopmostNoActivate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;
        try
        {
            var ex = GetWindowLong(hwnd, GwlExstyle);
            if ((ex & WsExTopmost) != 0)
                return;
            SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNomove | SwpNosize | SwpNoactivate);
        }
        catch { /* ignore */ }
    }

    public static readonly IntPtr HwndNotopmost = new(-2);

    /// <summary>
    /// SP-TOP: lift a non-topmost window to the top of the normal band without activating it
    /// (topmost then not-topmost; the window keeps its new place). Returns false when Win32 refused.
    /// </summary>
    public static bool RaiseNoActivate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        const uint flags = SwpNomove | SwpNosize | SwpNoactivate;
        return SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, flags)
            && SetWindowPos(hwnd, HwndNotopmost, 0, 0, 0, 0, flags);
    }

    /// <summary>True when the foreground window belongs to this process (preview / owned dialogs).</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsChild(IntPtr parent, IntPtr child);

    /// <summary>True when the foreground thread's keyboard focus is a child window of <paramref name="parent"/>
    /// (such as WebView2's browser window inside a WPF window).</summary>
    public static bool FocusIsInChildOf(IntPtr parent)
    {
        if (parent == IntPtr.Zero)
            return false;
        var info = new GuiThreadInfo { cbSize = Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(0, ref info))
            return false;
        return info.hwndFocus != IntPtr.Zero && info.hwndFocus != parent && IsChild(parent, info.hwndFocus);
    }

    public static bool IsOurProcessForeground()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return false;
        GetWindowThreadProcessId(fg, out var pid);
        if (pid == 0)
            return false;
        return pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    public const uint MonitorDefaultToNearest = 2;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo info);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct MonitorInfoEx
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct GuiThreadInfo
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>
    /// Best HWND for Explorer selection: focus control if available, else foreground.
    /// </summary>
    public static IntPtr GetExplorerContextHwnd()
    {
        var info = new GuiThreadInfo { cbSize = Marshal.SizeOf<GuiThreadInfo>() };
        if (GetGUIThreadInfo(0, ref info))
        {
            if (info.hwndFocus != IntPtr.Zero)
                return info.hwndFocus;
            if (info.hwndActive != IntPtr.Zero)
                return info.hwndActive;
        }

        return GetForegroundWindow();
    }

    /// <summary>Window under the mouse cursor (root-capable via TryFindExplorerShellWindow).</summary>
    public static IntPtr GetWindowUnderCursor()
    {
        if (!GetCursorPos(out var pt))
            return IntPtr.Zero;
        return WindowFromPoint(pt);
    }

    public static bool IsDesktopClass(string className) =>
        className is "Progman" or "WorkerW";

    [DllImport("user32.dll")]
    public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public const uint KeyeventfKeyup = 0x0002;

    /// <summary>True when the foreground thread has a text caret or an edit control focused.</summary>
    public static bool IsTextCaretFocused()
    {
        try
        {
            var info = new GuiThreadInfo { cbSize = Marshal.SizeOf<GuiThreadInfo>() };
            if (!GetGUIThreadInfo(0, ref info))
                return false;
            if (info.hwndCaret != IntPtr.Zero && (info.flags & 0x1) != 0)
                return true;
            foreach (var hwnd in new[] { info.hwndFocus, info.hwndCaret })
            {
                if (hwnd == IntPtr.Zero)
                    continue;
                if (IsEditClass(GetWindowClass(hwnd)))
                    return true;
            }
        }
        catch { /* not typing */ }

        return false;
    }

    /// <summary>
    /// True when Explorer/Desktop F2 rename (or in-place label edit) owns the caret.
    /// Space must type a space, not open/close preview.
    /// </summary>
    public static bool IsExplorerLabelEdit()
    {
        try
        {
            var info = new GuiThreadInfo { cbSize = Marshal.SizeOf<GuiThreadInfo>() };
            if (!GetGUIThreadInfo(0, ref info))
                return false;

            foreach (var hwnd in new[] { info.hwndFocus, info.hwndCaret })
            {
                if (hwnd == IntPtr.Zero)
                    continue;
                if (!IsEditClass(GetWindowClass(hwnd)))
                    continue;
                if (HasExplorerListAncestor(hwnd))
                    return true;
            }
        }
        catch { /* fail closed = not editing */ }

        return false;
    }

    /// <summary>
    /// True when the foreground window's keyboard focus is somewhere Space must type or press, not peek:
    /// any system caret (classic Edit, F2 rename, WPF and Chromium text fields), a classic edit class,
    /// or a XAML island. On Win11 Explorer the address bar, search box, tabs and command bar all live in
    /// XAML islands (focus = InputSiteWindowClass); the file list itself is DirectUIHWND and the Desktop
    /// is SysListView32, so a real file selection never matches.
    /// Measured 2026-12-01: list focus = DirectUIHWND, no caret; search focus = InputSiteWindowClass, no caret.
    /// </summary>
    public static bool IsForegroundTextFocus()
    {
        try
        {
            var info = new GuiThreadInfo { cbSize = Marshal.SizeOf<GuiThreadInfo>() };
            if (!GetGUIThreadInfo(0, ref info))
                return false;
            if (info.hwndCaret != IntPtr.Zero)
                return true;
            if (info.hwndFocus == IntPtr.Zero)
                return false;
            var cls = GetWindowClass(info.hwndFocus);
            return IsEditClass(cls) || IsXamlInputClass(cls) || cls is "ComboBox" or "ComboBoxEx32";
        }
        catch { return false; }
    }

    private static bool IsXamlInputClass(string cls) =>
        cls is "InputSiteWindowClass" or "Windows.UI.Input.InputSite.WindowClass"
            or "Microsoft.UI.Content.DesktopChildSiteBridge" or "XamlExplorerHostIslandWindow"
            or "UIXamlHostWindowClass" or "Windows.UI.Core.CoreWindow";

    /// <summary>Modifier keys held right now (safe on the low-level hook thread).</summary>
    public static (bool ctrl, bool shift, bool alt, bool win) HeldModifiers() => (
        (GetAsyncKeyState(0x11) & 0x8000) != 0,
        (GetAsyncKeyState(0x10) & 0x8000) != 0,
        (GetAsyncKeyState(0x12) & 0x8000) != 0,
        (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0);

    private static bool IsEditClass(string cls) =>
        cls is "Edit" or "RichEdit20W" or "RichEdit20A" or "RichEdit50W" ||
        cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);

    private static bool HasExplorerListAncestor(IntPtr hwnd)
    {
        var current = hwnd;
        for (var i = 0; i < 16 && current != IntPtr.Zero; i++)
        {
            var cls = GetWindowClass(current);
            if (cls is "SysListView32" or "DirectUIHWND" or "SHELLDLL_DefView"
                or "Progman" or "WorkerW" or "CabinetWClass" or "ExploreWClass")
                return true;

            var parent = GetParent(current);
            if (parent == IntPtr.Zero || parent == current)
            {
                var root = GetRootWindow(current);
                if (root != IntPtr.Zero && root != current)
                {
                    var rootCls = GetWindowClass(root);
                    if (rootCls is "Progman" or "WorkerW" or "CabinetWClass" or "ExploreWClass")
                        return true;
                }
                break;
            }
            current = parent;
        }
        return false;
    }

    /// <summary>Work-area rect for the monitor that owns hwnd (falls back to primary work area).</summary>
    public static bool TryGetMonitorWorkArea(IntPtr hwnd, out RECT work)
    {
        work = default;
        if (hwnd == IntPtr.Zero)
            return false;

        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
            return false;

        var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
        if (!GetMonitorInfo(monitor, ref info))
            return false;

        work = info.rcWork;
        return true;
    }

    public static string GetWindowClass(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return string.Empty;

        var sb = new StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static IntPtr GetRootWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return IntPtr.Zero;

        var root = GetAncestor(hwnd, GaRoot);
        return root != IntPtr.Zero ? root : hwnd;
    }

    public static bool IsExplorerShellClass(string className) =>
        className is "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW"
            or "ShellTabWindowClass"; // Win11 tabbed Explorer host

    /// <summary>Win11 File Explorer / Desktop chrome that lives under explorer.exe.</summary>
    public static bool IsExplorerViewClass(string className) =>
        className is "SysListView32" or "SHELLDLL_DefView" or "DirectUIHWND"
            or "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW"
            or "ShellTabWindowClass"
            or "Microsoft.UI.Content.DesktopChildSiteBridge"
            or "InputSiteWindowClass"
            or "UIXamlHostWindowClass"
            or "XamlExplorerHostIslandWindow";

    public static bool TryFindExplorerShellWindow(IntPtr hwnd, out IntPtr shellHwnd, out string className)
    {
        shellHwnd = IntPtr.Zero;
        className = string.Empty;

        var current = hwnd;
        for (var i = 0; i < 24 && current != IntPtr.Zero; i++)
        {
            var cls = GetWindowClass(current);
            if (IsExplorerShellClass(cls))
            {
                shellHwnd = current;
                className = cls;
                return true;
            }

            // Prefer GA_PARENT over GetParent — Win11 islands often break GetParent chains
            var parent = GetAncestor(current, GaParent);
            if (parent == IntPtr.Zero || parent == current)
            {
                parent = GetParent(current);
                if (parent == IntPtr.Zero || parent == current)
                    break;
            }
            current = parent;
        }

        var root = GetRootWindow(hwnd);
        var rootClass = GetWindowClass(root);
        if (IsExplorerShellClass(rootClass))
        {
            shellHwnd = root;
            className = rootClass;
            return true;
        }

        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    /// <summary>Collect Progman + all WorkerW HWNDs (multi-monitor desktop hosts).</summary>
    public static List<IntPtr> GetDesktopHostWindows()
    {
        var list = new List<IntPtr>();
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
            list.Add(progman);

        EnumWindows((hwnd, _) =>
        {
            if (GetWindowClass(hwnd) == "WorkerW" && IsWindowVisible(hwnd))
                list.Add(hwnd);
            return true;
        }, IntPtr.Zero);

        return list;
    }

    /// <summary>Desktop hosts that actually own icons (have SHELLDLL_DefView).</summary>
    public static List<IntPtr> GetDesktopIconHostWindows()
    {
        var hosts = new List<IntPtr>();
        foreach (var host in GetDesktopHostWindows())
        {
            if (FindShellDefView(host) != IntPtr.Zero)
                hosts.Add(host);
        }
        return hosts;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int StrCmpLogicalW(string psz1, string psz2);

    public const int WmKeyup = 0x0101;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr SetFocus(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteObject(IntPtr hObject);

    /// <summary>Find SHELLDLL_DefView under Explorer/Desktop host (Win10/11).</summary>
    public static IntPtr FindShellDefView(IntPtr shellHwnd)
    {
        if (shellHwnd == IntPtr.Zero)
            return IntPtr.Zero;

        var def = FindWindowEx(shellHwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (def != IntPtr.Zero)
            return def;

        // Win11: nested under ShellTabWindowClass / Microsoft.UI.Content.DesktopChildSiteBridge etc.
        return FindDescendantByClass(shellHwnd, "SHELLDLL_DefView", maxDepth: 10);
    }

    /// <summary>ListView / DirectUI that actually owns arrow navigation.</summary>
    public static IntPtr FindShellViewInputTarget(IntPtr shellHwnd)
    {
        var def = FindShellDefView(shellHwnd);
        if (def == IntPtr.Zero)
            return shellHwnd;

        var list = FindWindowEx(def, IntPtr.Zero, "SysListView32", null);
        if (list != IntPtr.Zero)
            return list;

        var dui = FindWindowEx(def, IntPtr.Zero, "DirectUIHWND", null);
        if (dui != IntPtr.Zero)
            return dui;

        return def;
    }

    public static IntPtr FindDescendantByClass(IntPtr parent, string className, int maxDepth)
    {
        if (parent == IntPtr.Zero || maxDepth < 0)
            return IntPtr.Zero;

        IntPtr child = IntPtr.Zero;
        while (true)
        {
            child = FindWindowEx(parent, child, null, null);
            if (child == IntPtr.Zero)
                break;

            if (string.Equals(GetWindowClass(child), className, StringComparison.OrdinalIgnoreCase))
                return child;

            var nested = FindDescendantByClass(child, className, maxDepth - 1);
            if (nested != IntPtr.Zero)
                return nested;
        }

        return IntPtr.Zero;
    }

    /// <summary>Post arrow key to Explorer/Desktop view so the real highlight moves.</summary>
    public static bool PostArrowToShellView(IntPtr shellHwnd, uint vk)
    {
        if (shellHwnd == IntPtr.Zero)
            return false;

        var target = FindShellViewInputTarget(shellHwnd);
        if (target == IntPtr.Zero)
            target = shellHwnd;

        // Brief focus attach so Win11 DirectUI accepts keys while preview is topmost
        var fg = GetForegroundWindow();
        var targetThread = GetWindowThreadProcessId(target, out _);
        var fgThread = GetWindowThreadProcessId(fg, out _);
        var thisThread = GetCurrentThreadId();
        var attachedFg = false;
        var attachedThis = false;

        try
        {
            if (fgThread != 0 && fgThread != targetThread)
                attachedFg = AttachThreadInput(fgThread, targetThread, true);
            if (thisThread != targetThread)
                attachedThis = AttachThreadInput(thisThread, targetThread, true);

            SetForegroundWindow(shellHwnd);
            SetFocus(target);

            var wp = new IntPtr(unchecked((int)vk));
            // lParam: repeat=1, scan omitted — enough for DefView/ListView
            var lp = new IntPtr(1);
            PostMessage(target, WmKeydown, wp, lp);
            PostMessage(target, WmKeyup, wp, new IntPtr(1 | (1 << 30) | (1 << 31)));
            return true;
        }
        finally
        {
            if (attachedThis)
                AttachThreadInput(thisThread, targetThread, false);
            if (attachedFg)
                AttachThreadInput(fgThread, targetThread, false);
        }
    }

    [DllImport("user32.dll")]
    public static extern uint GetDoubleClickTime();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern int RegisterApplicationRestart(string? pwzCommandLine, int dwFlags);


    [StructLayout(LayoutKind.Sequential)]
    public struct KbdLlHookStruct
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    // SP-HK: modifier state for the preview hotkey (Ctrl/Alt/Shift+Space).
    public const int VkShift = 0x10;
    public const int VkControl = 0x11;
    public const int VkMenu = 0x12;
    public const int VkLwin = 0x5B;
    public const int VkRwin = 0x5C;

    // GetAsyncKeyState is declared once, above (IsCtrlDown).
    private static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>Modifiers held right now. Read on the hook thread when Space goes down.</summary>
    public static HotkeyModifiers CurrentHotkeyModifiers()
    {
        var mods = HotkeyModifiers.None;
        if (IsKeyDown(VkControl)) mods |= HotkeyModifiers.Ctrl;
        if (IsKeyDown(VkMenu)) mods |= HotkeyModifiers.Alt;
        if (IsKeyDown(VkShift)) mods |= HotkeyModifiers.Shift;
        if (IsKeyDown(VkLwin) || IsKeyDown(VkRwin)) mods |= HotkeyModifiers.Win;
        return mods;
    }
}

