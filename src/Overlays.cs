using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>Janela "layered" (alpha por pixel) usada para bordas, barra de grupo e OSD.</summary>
public abstract class Layered
{
    static readonly Dictionary<IntPtr, Layered> map = new();
    static WndProc? proc;
    static bool registered;
    const string Cls = "MiniWinOverlay";
    public readonly IntPtr Hwnd;
    public bool Visible { get; private set; }

    protected Layered(bool clickThrough, bool topmost)
    {
        if (!registered)
        {
            proc = Proc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
                hInstance = GetModuleHandleW(null),
                hCursor = LoadCursorW(IntPtr.Zero, new IntPtr(32512)),
                lpszClassName = Cls,
            };
            RegisterClassExW(ref wc);
            registered = true;
        }
        uint ex = WS_EX_LAYERED | WS_EX_TOOLWINDOW_U | WS_EX_NOACTIVATE_U | (clickThrough ? WS_EX_TRANSPARENT : 0) | (topmost ? WS_EX_TOPMOST : 0);
        Hwnd = CreateWindowExW(ex, Cls, "", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        map[Hwnd] = this;
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (m == WM_MOUSEACTIVATE) return new IntPtr(3); // MA_NOACTIVATE
        if ((m == WM_LBUTTONDOWN || m == WM_LBUTTONUP || m == WM_MOUSEMOVE || m == WM_RBUTTONUP) && map.TryGetValue(h, out var o))
        {
            try
            {
                if (m == WM_LBUTTONDOWN)
                {
                    long v = l.ToInt64();
                    o.OnClick((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
                }
                o.OnMouse(m);
            }
            catch (Exception e) { Log.Write("overlay: " + e); }
            return IntPtr.Zero;
        }
        return DefWindowProcW(h, m, w, l);
    }

    protected virtual void OnClick(int x, int y) { }
    protected virtual void OnMouse(uint msg) { }

    public void Hide()
    {
        if (!Visible) return;
        ShowWindow(Hwnd, SW_HIDE);
        Visible = false;
    }

    public void Destroy()
    {
        map.Remove(Hwnd);
        DestroyWindow(Hwnd);
        Visible = false;
    }

    protected unsafe delegate void Painter(IntPtr dc, uint* px, int w, int h);

    protected unsafe void Present(RECT r, IntPtr? insertAfter, Painter draw)
    {
        int w = r.Width, h = r.Height;
        if (w <= 0 || h <= 0) { Hide(); return; }
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        var bi = new BITMAPINFO();
        bi.bmiHeader.biSize = 40; bi.bmiHeader.biWidth = w; bi.bmiHeader.biHeight = -h;
        bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
        IntPtr bmp = CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (bmp == IntPtr.Zero) { DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); return; }
        IntPtr old = SelectObject(mem, bmp);
        uint* px = (uint*)bits;
        for (int i = 0, n = w * h; i < n; i++) px[i] = 0;
        draw(mem, px, w, h);
        GdiFlush();

        var pos = new POINT(r.Left, r.Top); var size = new SIZE { cx = w, cy = h }; var src = new POINT(0, 0);
        var bl = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        UpdateLayeredWindow(Hwnd, screen, ref pos, ref size, mem, ref src, 0, ref bl, 2);

        SelectObject(mem, old); DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        uint fl = SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOMOVE | SWP_NOSIZE | (insertAfter == null ? SWP_NOZORDER : 0);
        SetWindowPos(Hwnd, insertAfter ?? IntPtr.Zero, 0, 0, 0, 0, fl);
        Visible = true;
    }

    public static uint Premul(byte r, byte g, byte b, double a)
    {
        a = Compat.Clamp(a, 0, 1);
        uint A = (uint)(a * 255 + 0.5);
        return (A << 24) | ((uint)(r * a + 0.5) << 16) | ((uint)(g * a + 0.5) << 8) | (uint)(b * a + 0.5);
    }

    static readonly Dictionary<(int, int, string), IntPtr> fonts = new();
    protected static IntPtr Font(int px, int weight, string face)
    {
        if (!fonts.TryGetValue((px, weight, face), out var f))
            fonts[(px, weight, face)] = f = CreateFontW(-px, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 4 /*ANTIALIASED*/, 0, face);
        return f;
    }

    /// <summary>Converte texto branco desenhado pelo GDI (alpha 0) em cobertura alpha sobre um fundo.</summary>
    /// <summary>Recolore o texto (já composto em branco sobre <paramref name="bg"/>) para a cor dada.</summary>
    protected static unsafe void Tint(uint* px, int w, int x0, int x1, int y0, int y1, (byte r, byte g, byte b, byte a) bg, byte r, byte g, byte b)
    {
        double bgA = bg.a / 255.0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                uint p = px[y * w + x];
                double a = (p >> 24) / 255.0;
                if (a <= bgA + 0.004 || bgA >= 1) continue;
                double cov = Compat.Clamp((a - bgA) / (1 - bgA), 0, 1);
                double cr = r * cov + bg.r * bgA * (1 - cov), cg = g * cov + bg.g * bgA * (1 - cov), cb = b * cov + bg.b * bgA * (1 - cov);
                px[y * w + x] = ((uint)(a * 255 + 0.5) << 24) | ((uint)(cr + 0.5) << 16) | ((uint)(cg + 0.5) << 8) | (uint)(cb + 0.5);
            }
    }

    protected static unsafe void Compose(uint* px, int w, int x0, int x1, int y0, int y1, (byte r, byte g, byte b, byte a) bg, double textA)
    {
        double bgA = bg.a / 255.0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                uint p = px[y * w + x];
                double cov = Math.Max((p >> 16) & 0xFF, Math.Max((p >> 8) & 0xFF, p & 0xFF)) / 255.0 * textA;
                double a = cov + bgA * (1 - cov);
                double cr = 255 * cov + bg.r * bgA * (1 - cov), cg = 255 * cov + bg.g * bgA * (1 - cov), cb = 255 * cov + bg.b * bgA * (1 - cov);
                px[y * w + x] = ((uint)(a * 255 + 0.5) << 24) | ((uint)(cr + 0.5) << 16) | ((uint)(cg + 0.5) << 8) | (uint)(cb + 0.5);
            }
    }

    protected static uint Grad((byte r, byte g, byte b, byte a) c1, (byte r, byte g, byte b, byte a) c2, double t)
    {
        t = Compat.Clamp(t, 0, 1);
        byte L(byte a, byte b) => (byte)(a + (b - a) * t);
        return Premul(L(c1.r, c2.r), L(c1.g, c2.g), L(c1.b, c2.b), L(c1.a, c2.a) / 255.0);
    }
}

/// <summary>Borda ativa com gradiente 45° (col.active_border do Omarchy). Quatro tiras finas = barato de redesenhar.</summary>
public sealed class Border
{
    sealed class Strip : Layered
    {
        public Strip() : base(true, false) { }
        public unsafe void Show(RECT part, RECT whole, (byte, byte, byte, byte) c1, (byte, byte, byte, byte) c2, IntPtr after)
        {
            Present(part, after, (dc, px, w, h) =>
            {
                double W = Math.Max(1, whole.Width), H = Math.Max(1, whole.Height);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        double gx = part.Left - whole.Left + x, gy = part.Top - whole.Top + y;
                        px[y * w + x] = Grad(c1, c2, (gx / W + gy / H) / 2);
                    }
            });
        }
    }

    readonly Strip[] s = { new(), new(), new(), new() };
    RECT last; IntPtr lastAfter;

    public void Show(RECT o, int b, (byte, byte, byte, byte) c1, (byte, byte, byte, byte) c2, IntPtr after, bool force = false)
    {
        if (!force && o.Same(last) && after == lastAfter && s[0].Visible) return;
        last = o; lastAfter = after;
        s[0].Show(new RECT(o.Left, o.Top, o.Right, o.Top + b), o, c1, c2, after);
        s[1].Show(new RECT(o.Left, o.Bottom - b, o.Right, o.Bottom), o, c1, c2, after);
        s[2].Show(new RECT(o.Left, o.Top + b, o.Left + b, o.Bottom - b), o, c1, c2, after);
        s[3].Show(new RECT(o.Right - b, o.Top + b, o.Right, o.Bottom - b), o, c1, c2, after);
    }

    public void Hide() { foreach (var x in s) x.Hide(); last = default; }
    public bool Owns(IntPtr h) => Array.Exists(s, x => x.Hwnd == h);
}

/// <summary>Barra de abas de um grupo (group.groupbar do Omarchy).</summary>
public sealed class GroupBar : Layered
{
    readonly Action<int> onClick;
    int tabs, tabW, gap;
    public GroupBar(Action<int> onClick) : base(false, false) { this.onClick = onClick; }

    protected override void OnClick(int x, int y)
    {
        if (tabs <= 0) return;
        int i = Compat.Clamp(x / Math.Max(1, tabW + gap), 0, tabs - 1);
        onClick(i);
    }

    public unsafe void Show(RECT r, IReadOnlyList<string> titles, int active, Config c, double scale, IntPtr after)
    {
        tabs = titles.Count; gap = (int)(5 * scale);
        tabW = Math.Max(1, (r.Width - gap * (tabs - 1)) / Math.Max(1, tabs));
        var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd); var ci = Config.Color(c.InactiveBorder);
        int fontPx = (int)(c.GroupbarFontSize * scale * 96 / 72);
        int ind = Math.Max(1, (int)scale);
        Present(r, after, (dc, px, w, h) =>
        {
            SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
            for (int i = 0; i < tabs; i++)
            {
                int x0 = i * (tabW + gap);
                SelectObject(dc, Font(fontPx, i == active ? 900 : 400, c.GroupbarFont));
                var tr = new RECT(x0 + 6, 0, x0 + tabW - 6, h - ind);
                DrawTextW(dc, titles[i], -1, ref tr, 0x1 | 0x4 | 0x20 | 0x8000); // CENTER|VCENTER|SINGLELINE|END_ELLIPSIS
            }
            GdiFlush();
            for (int i = 0; i < tabs; i++)
            {
                int x0 = i * (tabW + gap), x1 = Math.Min(w, x0 + tabW);
                bool act = i == active;
                Compose(px, w, x0, x1, 0, h - ind, act ? ((byte)0, (byte)0, (byte)0, (byte)0x40) : ((byte)0, (byte)0, (byte)0, (byte)0x20), act ? 1.0 : 0x90 / 255.0);
                for (int y = h - ind; y < h; y++)
                    for (int x = x0; x < x1; x++)
                        px[y * w + x] = act ? Grad(c1, c2, (x - x0) / (double)Math.Max(1, tabW)) : Premul(ci.r, ci.g, ci.b, ci.a / 255.0);
            }
            // gaps entre abas ficam transparentes
            for (int i = 0; i < tabs - 1; i++)
                for (int y = 0; y < h; y++)
                    for (int x = i * (tabW + gap) + tabW; x < Math.Min(w, (i + 1) * (tabW + gap)); x++) px[y * w + x] = 0;
        });
    }
}

/// <summary>Aviso rápido no centro do monitor ("2 · dwindle").</summary>
public sealed class Osd : Layered
{
    public Osd() : base(true, true) { }

    public unsafe void Show(Monitor m, string text, Config c)
    {
        int w = Math.Min(m.Work.Width - m.Px(40), m.Px(Math.Max(300, 60 + text.Length * 17))), h = m.Px(70), b = Math.Max(1, m.Px(c.BorderSize));
        var r = RECT.XYWH(m.Work.Center.X - w / 2, m.Work.Center.Y - h / 2, w, h);
        var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
        Present(r, HWND_TOPMOST, (dc, px, W, H) =>
        {
            SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
            SelectObject(dc, Font(m.Px(26), 700, c.GroupbarFont));
            var tr = new RECT(0, 0, W, H);
            DrawTextW(dc, text, -1, ref tr, 0x1 | 0x4 | 0x20);
            GdiFlush();
            Compose(px, W, 0, W, 0, H, ((byte)0x10, (byte)0x10, (byte)0x10, (byte)0xE0), 1.0);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (x < b || y < b || x >= W - b || y >= H - b)
                        px[y * W + x] = Grad(c1, c2, (x / (double)W + y / (double)H) / 2);
        });
    }
}
