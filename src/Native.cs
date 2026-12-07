using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MiniWin;

[StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct POINT
{
    public int X, Y;
    public POINT(int x, int y) { X = x; Y = y; }
}

[StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct RECT
{
    public int Left, Top, Right, Bottom;
    public RECT(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly bool IsEmpty => Width <= 0 || Height <= 0;
    public readonly POINT Center => new(Left + Width / 2, Top + Height / 2);
    public static RECT XYWH(int x, int y, int w, int h) => new(x, y, x + w, y + h);
    public readonly RECT Shrink(int d) => new(Left + d, Top + d, Right - d, Bottom - d);
    public readonly RECT Offset(int dx, int dy) => new(Left + dx, Top + dy, Right + dx, Bottom + dy);
    public readonly bool Contains(POINT p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
    public readonly bool Same(RECT o, int tol = 0) =>
        Math.Abs(Left - o.Left) <= tol && Math.Abs(Top - o.Top) <= tol &&
        Math.Abs(Right - o.Right) <= tol && Math.Abs(Bottom - o.Bottom) <= tol;
    public override readonly string ToString() => $"[{Left},{Top} {Width}x{Height}]";
}

public enum Dir { Left, Right, Up, Down }

internal static class N
{
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    public delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT r, IntPtr lParam);

    // styles
    public const long WS_CHILD = 0x40000000, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
    public const uint WS_POPUP = 0x80000000;
    public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW_U = 0x80, WS_EX_NOACTIVATE_U = 0x08000000;
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const uint GA_ROOT = 2, GA_ROOTOWNER = 3, GW_OWNER = 4;

    public const int SW_HIDE = 0, SW_SHOWNORMAL = 1, SW_SHOWNOACTIVATE = 4, SW_MINIMIZE = 6, SW_SHOWNA = 8, SW_RESTORE = 9;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40,
        SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000;
    public static readonly IntPtr HWND_TOP = IntPtr.Zero, HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);

    public const uint WM_DESTROY = 2, WM_KILLFOCUS = 8, WM_CLOSE = 0x10, WM_SETTINGCHANGE = 0x1A, WM_MOUSEACTIVATE = 0x21, WM_DISPLAYCHANGE = 0x7E,
        WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_CHAR = 0x102, WM_SYSKEYUP = 0x105, WM_COMMAND = 0x111, WM_TIMER = 0x113,
        WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205,
        WM_MOUSEWHEEL = 0x20A, WM_NULL = 0, WM_APP = 0x8000;
    public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_SYSTEM_MOVESIZESTART = 0x000A, EVENT_SYSTEM_MOVESIZEEND = 0x000B,
        EVENT_SYSTEM_MINIMIZESTART = 0x0016, EVENT_SYSTEM_MINIMIZEEND = 0x0017,
        EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_SHOW = 0x8002, EVENT_OBJECT_HIDE = 0x8003,
        EVENT_OBJECT_LOCATIONCHANGE = 0x800B, EVENT_OBJECT_NAMECHANGE = 0x800C,
        EVENT_OBJECT_CLOAKED = 0x8017, EVENT_OBJECT_UNCLOAKED = 0x8018;
    public const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;

    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;
    public const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; public uint priv; }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX
    {
        public uint cbSize, style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; public IntPtr hIconSm;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public uint bmiColors; }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct ICONINFO { [MarshalAs(UnmanagedType.Bool)] public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    const string U = "user32.dll", G = "gdi32.dll";

    [DllImport(U)] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport(U)] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport(U, EntryPoint = "SetWindowsHookExW")] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hmod, uint tid);
    [DllImport(U)] public static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport(U)] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern int GetMessageW(out MSG m, IntPtr h, uint min, uint max);
    [DllImport(U)] public static extern bool TranslateMessage(ref MSG m);
    [DllImport(U)] public static extern IntPtr DispatchMessageW(ref MSG m);
    [DllImport(U)] public static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern void PostQuitMessage(int code);
    [DllImport(U)] public static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
    [DllImport(U)] public static extern bool PostThreadMessageW(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport(U)] public static extern IntPtr SetCapture(IntPtr h);
    [DllImport(U)] public static extern bool ReleaseCapture();
    [DllImport(U)] public static extern IntPtr SetFocus(IntPtr h);
    [DllImport(U)] public static extern bool LockWorkStation();
    [DllImport(U)] public static extern bool MessageBeep(uint type);
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public uint BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    [DllImport("powrprof.dll")] public static extern byte SetSuspendState(byte hibernate, byte force, byte wakeupEventsDisabled);
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct MINMAXINFO { public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
    [DllImport(U)] public static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, ref MINMAXINFO l, uint flags, uint ms, out IntPtr result);
    [DllImport(U, EntryPoint = "SendMessageTimeoutW")] public static extern IntPtr SendMsgTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport(U, EntryPoint = "GetClassLongPtrW")] public static extern IntPtr GetClassLongPtr(IntPtr h, int index);
    [DllImport(U)] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
    [DllImport(U)] public static extern int GetSystemMetrics(int i);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern ushort RegisterClassExW(ref WNDCLASSEX wc);
    [DllImport(U, CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport(U)] public static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern bool DestroyWindow(IntPtr h);
    [DllImport(U)] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport(U)] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport(U)] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport(U)] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport(U)] public static extern bool IsWindow(IntPtr h);
    [DllImport(U)] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport(U)] public static extern bool IsIconic(IntPtr h);
    [DllImport(U)] public static extern bool IsZoomed(IntPtr h);
    [DllImport(U)] public static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);
    [DllImport(U)] public static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport(U)] public static extern IntPtr GetForegroundWindow();
    [DllImport(U)] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport(U)] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport(U)] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport(U)] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport(U)] public static extern bool EnumWindows(EnumWindowsProc p, IntPtr l);
    [DllImport(U)] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport(U)] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(IntPtr h, ref MONITORINFOEX mi);
    [DllImport(U)] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc p, IntPtr l);
    [DllImport(U)] public static extern bool GetCursorPos(out POINT p);
    [DllImport(U)] public static extern bool SetCursorPos(int x, int y);
    [DllImport(U)] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport(U)] public static extern short GetAsyncKeyState(int vk);
    [DllImport(U)] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport(U)] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport(U)] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport(U)] public static extern IntPtr GetDC(IntPtr h);
    [DllImport(U)] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport(U)]
    public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, uint key, ref BLENDFUNCTION blend, uint flags);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int DrawTextW(IntPtr dc, string s, int n, ref RECT r, uint fmt);
    [DllImport(U)] public static extern IntPtr CreatePopupMenu();
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(IntPtr m, uint flags, UIntPtr id, string? text);
    [DllImport(U)] public static extern int TrackPopupMenu(IntPtr m, uint flags, int x, int y, int r, IntPtr h, IntPtr rect);
    [DllImport(U)] public static extern bool DestroyMenu(IntPtr m);
    [DllImport(U)] public static extern IntPtr CreateIconIndirect(ref ICONINFO ii);
    [DllImport(U)] public static extern bool DestroyIcon(IntPtr h);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern IntPtr LoadImageW(IntPtr hInst, IntPtr name, uint type, int cx, int cy, uint load);
    [DllImport(U)] public static extern IntPtr LoadCursorW(IntPtr inst, IntPtr id);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string s);
    [DllImport(U)] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport(U)] public static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr fn);
    [DllImport(U)] public static extern bool KillTimer(IntPtr h, UIntPtr id);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int MessageBoxW(IntPtr h, string text, string caption, uint type);
    /// <summary>MessageBox that closes by itself after <paramref name="ms"/> (returns 32000 in that case).</summary>
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int MessageBoxTimeoutW(IntPtr h, string text, string caption, uint type, ushort lang, uint ms);

    [DllImport(G)] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport(G)] public static extern bool DeleteDC(IntPtr dc);
    [DllImport(G)] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport(G)] public static extern bool DeleteObject(IntPtr obj);
    [DllImport(G)] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
    [DllImport(G)] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, IntPtr data);
    [DllImport(G, CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike,
        uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport(G)] public static extern uint SetTextColor(IntPtr dc, uint c);
    [DllImport(G)] public static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport(G)] public static extern bool GdiFlush();
    [DllImport(G)] public static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
    [DllImport(G)] public static extern int SelectClipRgn(IntPtr dc, IntPtr region);
    [DllImport(U)] public static extern bool OpenClipboard(IntPtr owner);
    [DllImport(U)] public static extern bool CloseClipboard();
    [DllImport(U)] public static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr mem);
    [DllImport(G, CharSet = CharSet.Unicode)] public static extern bool GetTextExtentPoint32W(IntPtr dc, string s, int n, out SIZE size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool Shell_NotifyIconW(uint msg, ref NOTIFYICONDATA d);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr ShellExecuteW(IntPtr h, string verb, string file, string? args, string? dir, int show);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    // helpers
    public static long Style(IntPtr h) => GetWindowLongPtrW(h, GWL_STYLE).ToInt64();
    public static long ExStyle(IntPtr h) => GetWindowLongPtrW(h, GWL_EXSTYLE).ToInt64();

    public static string ClassName(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassNameW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string Title(IntPtr h)
    {
        int n = GetWindowTextLengthW(h);
        if (n <= 0) return "";
        var sb = new StringBuilder(n + 1);
        GetWindowTextW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int v, 4) == 0 && v != 0;

    /// <summary>Visible rect (without the invisible DWM resize borders).</summary>
    public static RECT VisRect(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, Marshal.SizeOf<RECT>()) == 0 && !r.IsEmpty) return r;
        GetWindowRect(h, out var w);
        return w;
    }

    public static bool KeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
}
