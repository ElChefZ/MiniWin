using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Live thumbnail of a window (DWM thumbnail). Used when an app won't shrink down
/// to its space: the real window is kept off screen and, in the space, a scaled-down image
/// of it shows, whole and without covering any neighbour. Clicking the thumbnail takes the window to
/// the big area.
/// </summary>
public sealed class MiniView
{
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct THUMBPROPS
    {
        public int dwFlags; public RECT rcDestination, rcSource; public byte opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
        [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
    }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref THUMBPROPS p);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int i);

    static readonly Dictionary<IntPtr, MiniView> map = new();
    static WndProc? proc;
    static bool registered;
    const string Cls = "MiniWinMiniView";

    public readonly IntPtr Hwnd;
    readonly Action onClick;
    IntPtr thumb, src;
    bool shown;

    public MiniView(Action onClick)
    {
        this.onClick = onClick;
        if (!registered)
        {
            proc = Proc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
                hInstance = GetModuleHandleW(null),
                hCursor = LoadCursorW(IntPtr.Zero, new IntPtr(32649)), // hand cursor
                hbrBackground = GetStockObject(4),                     // black
                lpszClassName = Cls,
            };
            RegisterClassExW(ref wc);
            registered = true;
        }
        Hwnd = CreateWindowExW(WS_EX_TOOLWINDOW_U | WS_EX_NOACTIVATE_U, Cls, "", WS_POPUP, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        map[Hwnd] = this;
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (m == WM_MOUSEACTIVATE) return new IntPtr(3); // MA_NOACTIVATE
        if (m == WM_LBUTTONUP && map.TryGetValue(h, out var v))
        {
            try { v.onClick(); } catch (Exception e) { Log.Write("thumbnail: " + e); }
            return IntPtr.Zero;
        }
        return DefWindowProcW(h, m, w, l);
    }

    /// <summary>Shows the thumbnail of <paramref name="source"/> filling <paramref name="r"/>. false = DWM refused.</summary>
    public bool Show(RECT r, IntPtr source)
    {
        if (thumb != IntPtr.Zero && src != source) { DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; }
        if (thumb == IntPtr.Zero)
        {
            if (DwmRegisterThumbnail(Hwnd, source, out thumb) != 0 || thumb == IntPtr.Zero) { thumb = IntPtr.Zero; return false; }
            src = source;
        }
        SetWindowPos(Hwnd, HWND_TOP, r.Left, r.Top, r.Width, r.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | (shown ? SWP_NOZORDER : 0));
        shown = true;

        // whole image, proportional and centred inside the space
        int sw = r.Width, sh = r.Height;
        if (DwmQueryThumbnailSourceSize(thumb, out var sz) == 0 && sz.cx > 0 && sz.cy > 0) { sw = sz.cx; sh = sz.cy; }
        double k = Math.Min(r.Width / (double)sw, r.Height / (double)sh);
        if (k > 1) k = 1;
        int dw = Math.Max(1, (int)(sw * k)), dh = Math.Max(1, (int)(sh * k));
        var p = new THUMBPROPS
        {
            dwFlags = 0x1 | 0x4 | 0x8 | 0x10, // destination | opacity | visible | client area only
            rcDestination = RECT.XYWH((r.Width - dw) / 2, (r.Height - dh) / 2, dw, dh),
            opacity = 255, fVisible = true, fSourceClientAreaOnly = false,
        };
        return DwmUpdateThumbnailProperties(thumb, ref p) == 0;
    }

    public void Hide()
    {
        if (!shown) return;
        ShowWindow(Hwnd, SW_HIDE);
        shown = false;
    }

    public void Destroy()
    {
        if (thumb != IntPtr.Zero) { DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; }
        map.Remove(Hwnd);
        DestroyWindow(Hwnd);
        shown = false;
    }
}
