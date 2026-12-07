using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>A tray icon (the "mini apps" that sit next to the Windows clock).</summary>
public sealed class TrayIcon
{
    public IntPtr Owner; public uint Id; public Guid Guid;
    public uint Callback, Version;
    public IntPtr Icon;          // our own copy of the icon (the app may destroy its own)
    public string Tip = "";
    public bool Hidden;
    internal readonly Dictionary<int, uint[]?> Pixels = new();
}

/// <summary>
/// Our own tray. Apps send their icons to the first "Shell_TrayWnd" window they find; MiniWin creates an
/// invisible window with that name, records the icons and passes everything on to the real taskbar, which keeps
/// working as usual. It is the same method alternative Windows taskbars use.
/// </summary>
public static class TrayHost
{
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

    /// <summary>Passes on to the real taskbar, but gives up after 3 s if Explorer is hung (MiniWin must not hang with it:
    /// it is the same thread that handles the keyboard shortcuts).</summary>
    static IntPtr Forward(IntPtr r, uint m, IntPtr w, IntPtr l) =>
        SendMessageTimeoutW(r, m, w, l, 0x2 /*SMTO_ABORTIFHUNG*/, 3000, out var res) != IntPtr.Zero ? res : IntPtr.Zero;
    [DllImport("user32.dll")] static extern bool SendNotifyMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr CopyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();

    const uint WM_COPYDATA = 0x4A;
    const int Signature = 0x34753423, Nid = 8; // header: signature + command; then NOTIFYICONDATA in 32-bit layout
    const int OffOwner = Nid + 4, OffId = Nid + 8, OffFlags = Nid + 12, OffCallback = Nid + 16, OffIcon = Nid + 20, OffTip = Nid + 24,
              OffState = Nid + 280, OffMask = Nid + 284, OffVersion = Nid + 800, OffGuid = Nid + 936;

    static WndProc? proc;
    static IntPtr real;
    static readonly List<TrayIcon> icons = new();

    /// <summary>Our tray window (zero if off).</summary>
    public static IntPtr Hwnd { get; private set; }

    /// <summary>Called when an icon is added, removed or changed.</summary>
    public static Action? Changed;

    /// <summary>Visible icons, in the order they arrived.</summary>
    public static List<TrayIcon> Icons => icons.Where(i => !i.Hidden && i.Icon != IntPtr.Zero && i.Callback != 0).ToList();

    public static void Start()
    {
        if (Hwnd != IntPtr.Zero) return;
        try
        {
            proc = Proc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
                hInstance = GetModuleHandleW(null),
                lpszClassName = "Shell_TrayWnd",
            };
            RegisterClassExW(ref wc);
            Hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW_U | WS_EX_NOACTIVATE_U, "Shell_TrayWnd", "", WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
            if (Hwnd == IntPtr.Zero) { Log.Write("tray: could not create the window"); return; }
            Raise();
            // ask apps to send their icons again (the same notice Windows sends when the taskbar restarts)
            SendNotifyMessageW(new IntPtr(0xFFFF), RegisterWindowMessageW("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception e) { Log.Write("tray: " + e.Message); }
    }

    public static void Stop()
    {
        if (Hwnd == IntPtr.Zero) return;
        try { DestroyWindow(Hwnd); } catch { }
        Hwnd = IntPtr.Zero;
        foreach (var i in icons) if (i.Icon != IntPtr.Zero) DestroyIcon(i.Icon);
        icons.Clear();
    }

    /// <summary>The real taskbar (Explorer's), where everything is passed on to.</summary>
    static IntPtr Real()
    {
        if (real != IntPtr.Zero && IsWindow(real)) return real;
        real = IntPtr.Zero;
        uint me = GetCurrentProcessId();
        for (IntPtr h = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); h != IntPtr.Zero; h = FindWindowExW(IntPtr.Zero, h, "Shell_TrayWnd", null))
        {
            if (h == Hwnd) continue;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid != me) { real = h; break; }
        }
        return real;
    }

    /// <summary>Stays in front of the real taskbar (that's how apps find ours first) and copies its position.</summary>
    static void Raise()
    {
        if (Hwnd == IntPtr.Zero) return;
        IntPtr r = Real();
        if (r != IntPtr.Zero && GetWindowRect(r, out var rc))
            SetWindowPos(Hwnd, HWND_TOPMOST, rc.Left, rc.Top, rc.Width, rc.Height, SWP_NOACTIVATE);
        else SetWindowPos(Hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE);
    }

    /// <summary>Every second: stays in front and removes icons of apps that closed without telling.</summary>
    public static void Tick()
    {
        if (Hwnd == IntPtr.Zero) return;
        Raise();
        int before = icons.Count;
        foreach (var dead in icons.Where(i => !IsWindow(i.Owner)).ToList()) Remove(dead);
        if (icons.Count != before) Changed?.Invoke();
    }

    static void Remove(TrayIcon i)
    {
        if (i.Icon != IntPtr.Zero) DestroyIcon(i.Icon);
        icons.Remove(i);
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            if (m == WM_COPYDATA && l != IntPtr.Zero)
            {
                IntPtr r = Real();
                IntPtr res = r != IntPtr.Zero ? Forward(r, m, w, l) : new IntPtr(1);
                try { Note(Marshal.PtrToStructure<COPYDATASTRUCT>(l)); } catch (Exception e) { Log.Write("tray: " + e.Message); }
                return res;
            }
            // other requests made to the taskbar (commands, private messages) go on to the real one
            if (m == 0x0111 /*WM_COMMAND*/ || (m >= 0x0400 && m < 0xC000))
            {
                IntPtr r = Real();
                if (r != IntPtr.Zero) return Forward(r, m, w, l);
            }
        }
        catch (Exception e) { Log.Write("tray: " + e.Message); }
        return DefWindowProcW(h, m, w, l);
    }

    static void Note(COPYDATASTRUCT cd)
    {
        if (cd.dwData.ToInt64() != 1 || cd.lpData == IntPtr.Zero || cd.cbData < OffTip) return;
        IntPtr p = cd.lpData;
        if (Marshal.ReadInt32(p, 0) != Signature) return;
        int cmd = Marshal.ReadInt32(p, 4);
        uint flags = (uint)Marshal.ReadInt32(p, OffFlags);
        IntPtr owner = new IntPtr((long)(uint)Marshal.ReadInt32(p, OffOwner));
        uint id = (uint)Marshal.ReadInt32(p, OffId);
        Guid guid = (flags & 0x20 /*NIF_GUID*/) != 0 && cd.cbData >= OffGuid + 16 ? Marshal.PtrToStructure<Guid>(p + OffGuid) : Guid.Empty;
        var ic = guid != Guid.Empty ? icons.FirstOrDefault(i => i.Guid == guid) : icons.FirstOrDefault(i => i.Guid == Guid.Empty && i.Owner == owner && i.Id == id);

        if (cmd == 2 /*NIM_DELETE*/) { if (ic != null) { Remove(ic); Changed?.Invoke(); } return; }
        if (cmd == 4 /*NIM_SETVERSION*/) { if (ic != null && cd.cbData >= OffVersion + 4) ic.Version = (uint)Marshal.ReadInt32(p, OffVersion); return; }
        if (cmd != 0 /*NIM_ADD*/ && cmd != 1 /*NIM_MODIFY*/) return;
        if (!IsWindow(owner)) return;
        GetWindowThreadProcessId(owner, out uint opid);
        if (opid == GetCurrentProcessId()) return; // MiniWin's own icon doesn't go into the panel
        if (ic == null)
        {
            if (icons.Count >= 64) return;
            ic = new TrayIcon { Owner = owner, Id = id, Guid = guid };
            icons.Add(ic);
        }
        ic.Owner = owner; ic.Id = id;
        if ((flags & 0x1 /*NIF_MESSAGE*/) != 0) ic.Callback = (uint)Marshal.ReadInt32(p, OffCallback);
        if ((flags & 0x2 /*NIF_ICON*/) != 0)
        {
            IntPtr src = new IntPtr((long)(uint)Marshal.ReadInt32(p, OffIcon));
            IntPtr copy = src != IntPtr.Zero ? CopyIcon(src) : IntPtr.Zero;
            if (copy != IntPtr.Zero || src == IntPtr.Zero)
            {
                if (ic.Icon != IntPtr.Zero) DestroyIcon(ic.Icon);
                ic.Icon = copy; ic.Pixels.Clear();
            }
        }
        if ((flags & 0x4 /*NIF_TIP*/) != 0)
        {
            int chars = Math.Min(128, (cd.cbData - OffTip) / 2);
            string tip = chars > 0 ? Marshal.PtrToStringUni(p + OffTip, chars) ?? "" : "";
            int end = tip.IndexOf('\0');
            ic.Tip = (end >= 0 ? tip.Substring(0, end) : tip).Replace("\r", "").Replace('\n', ' ').Trim();
        }
        if ((flags & 0x8 /*NIF_STATE*/) != 0 && cd.cbData >= OffMask + 4)
        {
            uint state = (uint)Marshal.ReadInt32(p, OffState), mask = (uint)Marshal.ReadInt32(p, OffMask);
            if ((mask & 1) != 0) ic.Hidden = (state & 1 /*NIS_HIDDEN*/) != 0;
        }
        Changed?.Invoke();
    }

    /// <summary>Click on an icon: sends the app the same notice the Windows tray would.</summary>
    public static void Click(TrayIcon ic, bool right, POINT at)
    {
        if (!IsWindow(ic.Owner) || ic.Callback == 0) return;
        GetWindowThreadProcessId(ic.Owner, out uint pid);
        AllowSetForegroundWindow(pid); // lets the app bring its window or menu to the front
        var events = right ? new uint[] { 0x204, 0x205, 0x7B /*WM_CONTEXTMENU*/ } : new uint[] { 0x201, 0x202, 0x400 /*NIN_SELECT*/ };
        bool v4 = ic.Version >= 4;
        for (int i = 0; i < events.Length; i++)
        {
            if (i == 2 && !v4) break; // the third notice only exists in the new format
            if (v4) PostMessageW(ic.Owner, ic.Callback, new IntPtr(((at.Y & 0xFFFF) << 16) | (at.X & 0xFFFF)), new IntPtr((long)((ic.Id & 0xFFFF) << 16 | events[i])));
            else PostMessageW(ic.Owner, ic.Callback, new IntPtr((long)ic.Id), new IntPtr((long)events[i]));
        }
    }

    /// <summary>Icon ready to paint in the panel (color already multiplied by transparency), at size×size.</summary>
    public static unsafe uint[]? Pixels(TrayIcon ic, int size)
    {
        if (size <= 0 || size > 64 || ic.Icon == IntPtr.Zero) return null;
        if (ic.Pixels.TryGetValue(size, out var hit)) return hit;
        uint[]? img = null;
        try
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
            var bi = new BITMAPINFO();
            bi.bmiHeader.biSize = 40; bi.bmiHeader.biWidth = size; bi.bmiHeader.biHeight = -size; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
            IntPtr bmp = CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (bmp != IntPtr.Zero)
            {
                // draw on black and on white: the difference gives the transparency of each pixel
                IntPtr old = SelectObject(mem, bmp);
                uint* p = (uint*)bits; int n = size * size;
                var black = new uint[n];
                for (int i = 0; i < n; i++) p[i] = 0;
                DrawIconEx(mem, 0, 0, ic.Icon, size, size, 0, IntPtr.Zero, 3 /*DI_NORMAL*/); GdiFlush();
                for (int i = 0; i < n; i++) { black[i] = p[i]; p[i] = 0x00FFFFFF; }
                DrawIconEx(mem, 0, 0, ic.Icon, size, size, 0, IntPtr.Zero, 3); GdiFlush();
                img = new uint[n];
                for (int i = 0; i < n; i++)
                {
                    uint bk = black[i], wh = p[i];
                    int rb = (int)((bk >> 16) & 255), gb = (int)((bk >> 8) & 255), bb = (int)(bk & 255);
                    int diff = ((int)((wh >> 16) & 255) - rb + (int)((wh >> 8) & 255) - gb + (int)(wh & 255) - bb) / 3;
                    int a = Compat.Clamp(255 - diff, 0, 255);
                    if (a == 0) continue;
                    img[i] = ((uint)a << 24) | ((uint)Math.Min(rb, a) << 16) | ((uint)Math.Min(gb, a) << 8) | (uint)Math.Min(bb, a);
                }
                SelectObject(mem, old); DeleteObject(bmp);
            }
            DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
        catch (Exception e) { Log.Write("tray: " + e.Message); }
        return ic.Pixels[size] = img;
    }
}
