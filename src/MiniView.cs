using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Miniatura ao vivo de uma janela (thumbnail do DWM). Usada quando um app não aceita encolher
/// até o espaço dele: a janela real fica guardada fora da tela e, no espaço, aparece a imagem
/// dela reduzida, inteira e sem cobrir nenhuma vizinha. Clicar na miniatura leva a janela para
/// a área grande.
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
                hCursor = LoadCursorW(IntPtr.Zero, new IntPtr(32649)), // mãozinha
                hbrBackground = GetStockObject(4),                     // preto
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
            try { v.onClick(); } catch (Exception e) { Log.Write("miniatura: " + e); }
            return IntPtr.Zero;
        }
        return DefWindowProcW(h, m, w, l);
    }

    /// <summary>Mostra a miniatura de <paramref name="source"/> ocupando <paramref name="r"/>. false = o DWM recusou.</summary>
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

        // imagem inteira, proporcional e centralizada dentro do espaço
        int sw = r.Width, sh = r.Height;
        if (DwmQueryThumbnailSourceSize(thumb, out var sz) == 0 && sz.cx > 0 && sz.cy > 0) { sw = sz.cx; sh = sz.cy; }
        double k = Math.Min(r.Width / (double)sw, r.Height / (double)sh);
        if (k > 1) k = 1;
        int dw = Math.Max(1, (int)(sw * k)), dh = Math.Max(1, (int)(sh * k));
        var p = new THUMBPROPS
        {
            dwFlags = 0x1 | 0x4 | 0x8 | 0x10, // destino | opacidade | visível | área do cliente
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
