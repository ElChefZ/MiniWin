using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>"Layered" window (per-pixel alpha) used for borders, the group bar and the OSD.</summary>
public abstract class Layered
{
    static readonly Dictionary<IntPtr, Layered> map = new();
    static WndProc? proc;
    static bool registered;
    const string Cls = "MiniWinOverlay";
    public readonly IntPtr Hwnd;
    public bool Visible { get; private set; }
    /// <summary>true = the window takes focus and keyboard (launcher); the others never take the focus from the app.</summary>
    readonly bool focusable;

    protected Layered(bool clickThrough, bool topmost, bool focusable = false)
    {
        this.focusable = focusable;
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
        uint ex = WS_EX_LAYERED | WS_EX_TOOLWINDOW_U | (focusable ? 0 : WS_EX_NOACTIVATE_U) | (clickThrough ? WS_EX_TRANSPARENT : 0) | (topmost ? WS_EX_TOPMOST : 0);
        Hwnd = CreateWindowExW(ex, Cls, "", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        map[Hwnd] = this;
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        map.TryGetValue(h, out var f);
        if (m == WM_MOUSEACTIVATE && (f == null || !f.focusable)) return new IntPtr(3); // MA_NOACTIVATE
        if (f != null && f.focusable && (m == WM_KEYDOWN || m == WM_CHAR || m == WM_KILLFOCUS || m == WM_CLOSE))
        {
            // WM_CLOSE (Alt+F4) only closes the panel, never destroys the window
            try { f.OnKey(m == WM_CLOSE ? WM_KILLFOCUS : m, (int)w.ToInt64()); }
            catch (Exception e) { Log.Write("overlay: " + e); }
            return IntPtr.Zero;
        }
        if (m == WM_MOUSEWHEEL && f != null && f.focusable)
        {
            try { f.OnWheel((short)((w.ToInt64() >> 16) & 0xFFFF)); }
            catch (Exception e) { Log.Write("overlay: " + e); }
            return IntPtr.Zero;
        }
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
    protected virtual void OnKey(uint msg, int code) { }
    protected virtual void OnWheel(int delta) { }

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
    static readonly bool variable = System.IO.File.Exists(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "SegUIVar.ttf"));
    [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetTextFaceW(IntPtr dc, int count, System.Text.StringBuilder face);

    /// <summary>
    /// Fine typography, Apple style: body text in Semilight, small titles in Semibold, large numbers and titles
    /// in Light/Regular. On Windows 11 it uses Segoe UI Variable in the optical cut for the size; on 10, Segoe UI.
    /// If a cut isn't installed, falls back to the normal weight of the same family.
    /// </summary>
    protected static IntPtr Font(int px, int weight, string face)
    {
        if (face != "Segoe UI") return Make(px, weight, face);
        string family = variable ? (px <= 11 ? "Segoe UI Variable Small" : px >= 20 ? "Segoe UI Variable Display" : "Segoe UI Variable Text") : "Segoe UI";
        string style; int w;
        if (weight >= 600) { if (px >= 16) { style = ""; w = 400; } else { style = "Semibold"; w = 600; } }
        else if (px >= 20) { style = "Light"; w = 300; }
        else if (px <= 10) { style = ""; w = 400; }   // very small text becomes unreadable when too thin
        else { style = "Semilight"; w = 350; }
        if (style.Length == 0) return Make(px, w, family);
        var key = (px, -w, family);
        if (fonts.TryGetValue(key, out var hit)) return hit;
        IntPtr f = Make(px, w, family + " " + style);
        if (!Has(f, family + " " + style)) f = Make(px, w >= 600 ? 600 : 400, family); // that cut isn't installed
        return fonts[key] = f;
    }

    static IntPtr Make(int px, int weight, string face)
    {
        if (!fonts.TryGetValue((px, weight, face), out var f))
            fonts[(px, weight, face)] = f = CreateFontW(-px, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 4 /*ANTIALIASED*/, 0, face);
        return f;
    }

    /// <summary>Did Windows swap the requested font for another? (happens when the cut doesn't exist)</summary>
    static bool Has(IntPtr font, string face)
    {
        try
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            IntPtr old = SelectObject(dc, font);
            var sb = new System.Text.StringBuilder(64);
            GetTextFaceW(dc, sb.Capacity, sb);
            SelectObject(dc, old); ReleaseDC(IntPtr.Zero, dc);
            return string.Equals(sb.ToString(), face, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>Turns white text drawn by GDI (alpha 0) into alpha coverage over a background.</summary>
    /// <summary>Recolors the text (already composed in white over <paramref name="bg"/>) to the given color.</summary>
    protected static unsafe void Tint(uint* px, int w, int x0, int x1, int y0, int y1, (byte r, byte g, byte b, byte a) bg, byte r, byte g, byte b)
    {
        double bgA = bg.a / 255.0;
        if (Theme.Shadowed && bg.a < 32)
        {
            // almost colorless glass: the text is the bright part (the shadow is black); recolor only it and keep the shadow
            // separate the text from the glass tone: the tone left at each pixel is bg × alpha × (1 − a) / (1 − background alpha);
            // without this, the whole rectangle was recolored and a box showed behind the item
            double keep = bgA >= 1 ? 0 : 1 / (1 - bgA);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    uint p = px[y * w + x];
                    double a = (p >> 24) / 255.0, rest = (1 - a) * keep * bgA;
                    double tr = bg.r * rest, tg = bg.g * rest, tb = bg.b * rest;
                    double c = Compat.Clamp((((p >> 16) & 0xFF) - tr) / 255.0, 0, 1);
                    if (c <= 0.01) continue;
                    double cr = r * c + tr, cg = g * c + tg, cb = b * c + tb;
                    px[y * w + x] = (p & 0xFF000000) | ((uint)Math.Min(255, cr + 0.5) << 16) | ((uint)Math.Min(255, cg + 0.5) << 8) | (uint)Math.Min(255, cb + 0.5);
                }
            return;
        }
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
        if (Theme.Shadowed && bg.a < 32) { ComposeShadowed(px, w, x0, x1, y0, y1, bg, textA); return; }
        double bgA = bg.a / 255.0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                uint p = px[y * w + x];
                double cov = Math.Max((p >> 16) & 0xFF, Math.Max((p >> 8) & 0xFF, p & 0xFF)) / 255.0 * textA;
                double a = cov + bgA * (1 - cov);
                var fg = Theme.Fg;
                double cr = fg.r * cov + bg.r * bgA * (1 - cov), cg = fg.g * cov + bg.g * bgA * (1 - cov), cb = fg.b * cov + bg.b * bgA * (1 - cov);
                px[y * w + x] = ((uint)(a * 255 + 0.5) << 24) | ((uint)(cr + 0.5) << 16) | ((uint)(cg + 0.5) << 8) | (uint)(cb + 0.5);
            }
    }

    /// <summary>No background: white text with a soft dark shadow below (1 px down and right), readable on any wallpaper.</summary>
    static unsafe void ComposeShadowed(uint* px, int w, int x0, int x1, int y0, int y1, (byte r, byte g, byte b, byte a) bg, double textA)
    {
        int cw = x1 - x0, ch = y1 - y0;
        if (cw <= 0 || ch <= 0) return;
        var cov = new float[cw * ch];
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                uint p = px[(y + y0) * w + x + x0];
                cov[y * cw + x] = (float)(Math.Max((p >> 16) & 0xFF, Math.Max((p >> 8) & 0xFF, p & 0xFF)) / 255.0 * textA);
            }
        double bgA = bg.a / 255.0;
        var fg = Theme.Fg;
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                double c = cov[y * cw + x];
                // shadow: the text shifted and slightly spread
                double sh = 0;
                for (int dy = 0; dy <= 2; dy++)
                    for (int dx = 0; dx <= 2; dx++)
                    {
                        int sx = x - dx, sy = y - dy;
                        if (sx < 0 || sy < 0) continue;
                        double k = dx == 1 && dy == 1 ? 0.6 : (dx + dy == 1 ? 0.45 : 0.2);
                        sh = Math.Max(sh, cov[sy * cw + sx] * k);
                    }
                double under = sh + bgA * (1 - sh);                // black shadow over the glass tone
                double a = c + under * (1 - c);
                double tone = bgA * (1 - sh) * (1 - c);            // the glass tone shows where there's neither text nor shadow
                double cr = fg.r * c + bg.r * tone, cg = fg.g * c + bg.g * tone, cb = fg.b * c + bg.b * tone;
                px[(y + y0) * w + x + x0] = ((uint)(a * 255 + 0.5) << 24) | ((uint)(cr + 0.5) << 16) | ((uint)(cg + 0.5) << 8) | (uint)(cb + 0.5);
            }
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct ACCENTPOLICY { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct WINCOMPATTRDATA { public int Attribute; public IntPtr Data; public int Size; }
    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr h, ref WINCOMPATTRDATA d);
    int backdrop = -1;

    /// <summary>Turns the Windows blur behind the window on (or off), per theme. Only acts when the theme changes.</summary>
    protected void Backdrop()
    {
        int want = Theme.Blur;
        if (want == backdrop) return;
        backdrop = want;
        try
        {
            // the color stays almost zero: MiniWin paints the glass tone on top itself
            var ap = new ACCENTPOLICY { State = want, Flags = want == 4 ? 2 : 0, Color = want == 4 ? 0x01FFFFFFu : 0u };
            int size = Marshal.SizeOf<ACCENTPOLICY>();
            IntPtr mem = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(ap, mem, false);
                var data = new WINCOMPATTRDATA { Attribute = 19 /*WCA_ACCENT_POLICY*/, Data = mem, Size = size };
                SetWindowCompositionAttribute(Hwnd, ref data);
            }
            finally { Marshal.FreeHGlobal(mem); }
        }
        catch (Exception e) { Log.Write("glass: " + e.Message); }
    }

    /// <summary>Glass finish: a diagonal sheen (pearl) or highlights along the inner edges (liquid).</summary>
    protected static unsafe void GlassFinish(uint* px, int w, int h, double s)
    {
        if (Theme.Mode == "pearl")
        {
            // soft sheen coming from the top-left corner
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double t = (x / (double)w + y / (double)h) / 2, k = 0.28 * Math.Max(0, 1 - t * 1.6);
                    if (k > 0.004) Over(px, y * w + x, 255, 255, 255, k);
                }
        }
        else if (Theme.Mode == "liquid")
        {
            // inner glow fading in ~28 px, a bright line on top and a fainter one at the bottom
            int glow = Math.Max(4, (int)(28 * s)), top = Math.Max(1, (int)(2 * s));
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int d = Math.Min(Math.Min(x, w - 1 - x), Math.Min(y, h - 1 - y));
                    double k = d < glow ? 0.22 * (1 - d / (double)glow) * (1 - d / (double)glow) : 0;
                    if (y < top) k = Math.Max(k, 0.75);
                    else if (y >= h - top) k = Math.Max(k, 0.30);
                    if (k > 0.004) Over(px, y * w + x, 255, 255, 255, k);
                }
        }
    }

    static unsafe void Over(uint* px, int i, byte cr, byte cg, byte cb, double a)
    {
        uint p = px[i]; double inv = 1 - a;
        uint A = (uint)Math.Min(255, a * 255 + (p >> 24) * inv + 0.5), R = (uint)Math.Min(255, cr * a + ((p >> 16) & 0xFF) * inv + 0.5);
        uint G = (uint)Math.Min(255, cg * a + ((p >> 8) & 0xFF) * inv + 0.5), B = (uint)Math.Min(255, cb * a + (p & 0xFF) * inv + 0.5);
        px[i] = (A << 24) | (R << 16) | (G << 8) | B;
    }

    /// <summary>Lays a translucent layer of color over the area (button background, highlight, line).</summary>
    protected static unsafe void Wash(uint* px, int w, int h, RECT r, byte cr, byte cg, byte cb, double a)
    {
        uint sa = (uint)(a * 255 + 0.5), sr = (uint)(cr * a + 0.5), sg = (uint)(cg * a + 0.5), sb = (uint)(cb * a + 0.5), inv = 255 - sa;
        for (int y = Math.Max(0, r.Top); y < Math.Min(h, r.Bottom); y++)
            for (int x = Math.Max(0, r.Left); x < Math.Min(w, r.Right); x++)
            {
                uint p = px[y * w + x];
                uint A = Math.Min(255, sa + ((p >> 24) * inv + 127) / 255), R = Math.Min(255, sr + (((p >> 16) & 0xFF) * inv + 127) / 255);
                uint G = Math.Min(255, sg + (((p >> 8) & 0xFF) * inv + 127) / 255), B = Math.Min(255, sb + ((p & 0xFF) * inv + 127) / 255);
                px[y * w + x] = (A << 24) | (R << 16) | (G << 8) | B;
            }
    }

    /// <summary>Paints a size×size image (color already multiplied by transparency) on top; k = opacity 0–255.</summary>
    protected static unsafe void Blit(uint* px, int w, int h, int x0, int y0, uint[] img, int size, uint k)
    {
        for (int yy = 0; yy < size; yy++)
            for (int xx = 0; xx < size; xx++)
            {
                int X = x0 + xx, Y = y0 + yy;
                if (X < 0 || Y < 0 || X >= w || Y >= h) continue;
                uint src = img[yy * size + xx];
                uint sa = (src >> 24) * k / 255;
                if (sa == 0) continue;
                uint sr = ((src >> 16) & 0xFF) * k / 255, sg = ((src >> 8) & 0xFF) * k / 255, sb = (src & 0xFF) * k / 255;
                uint p = px[Y * w + X], inv = 255 - sa;
                uint A = Math.Min(255, sa + ((p >> 24) * inv + 127) / 255), R = Math.Min(255, sr + (((p >> 16) & 0xFF) * inv + 127) / 255);
                uint Gc = Math.Min(255, sg + (((p >> 8) & 0xFF) * inv + 127) / 255), B = Math.Min(255, sb + ((p & 0xFF) * inv + 127) / 255);
                px[Y * w + X] = (A << 24) | (R << 16) | (Gc << 8) | B;
            }
    }

    protected static uint Grad((byte r, byte g, byte b, byte a) c1, (byte r, byte g, byte b, byte a) c2, double t)
    {
        t = Compat.Clamp(t, 0, 1);
        byte L(byte a, byte b) => (byte)(a + (b - a) * t);
        return Premul(L(c1.r, c2.r), L(c1.g, c2.g), L(c1.b, c2.b), L(c1.a, c2.a) / 255.0);
    }
}

/// <summary>Active border with a 45° gradient (Omarchy's col.active_border). Four thin strips = cheap to redraw.</summary>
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

/// <summary>A group's tab bar (Omarchy's group.groupbar).</summary>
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
            // gaps between tabs stay transparent
            for (int i = 0; i < tabs - 1; i++)
                for (int y = 0; y < h; y++)
                    for (int x = i * (tabW + gap) + tabW; x < Math.Min(w, (i + 1) * (tabW + gap)); x++) px[y * w + x] = 0;
        });
    }
}

/// <summary>To-do alarm notice: stays at the top of the screen until the person clicks OK or snoozes 10 minutes.</summary>
public sealed class AlarmCard : Layered
{
    public Action? Dismissed, Snoozed;
    RECT snoozeR;
    public AlarmCard() : base(false, true) { }

    protected override void OnClick(int x, int y)
    {
        bool snooze = snoozeR.Contains(new POINT(x, y));
        Hide();
        if (snooze) Snoozed?.Invoke(); else Dismissed?.Invoke();
    }

    public unsafe void Show(RECT monitor, double s, Config c, string text, string when, string okLabel, string snoozeLabel, string bell)
    {
        int w = Math.Min((int)(460 * s), monitor.Width - (int)(40 * s)), h = (int)(72 * s), pad = (int)(16 * s), bw = (int)(84 * s), ic = (int)(40 * s);
        var r = RECT.XYWH(monitor.Left + (monitor.Width - w) / 2, monitor.Top + (int)(48 * s), w, h);
        var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
        var bg = Theme.Sheet(0xF6);
        snoozeR = new RECT(w - pad - bw, (h - (int)(30 * s)) / 2, w - pad, (h + (int)(30 * s)) / 2);
        var okR = new RECT(snoozeR.Left - (int)(6 * s) - (int)(52 * s), snoozeR.Top, snoozeR.Left - (int)(6 * s), snoozeR.Bottom);
        var sn = snoozeR;
        Present(r, HWND_TOPMOST, (dc, px, W, H) =>
        {
            SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
            SelectObject(dc, Font((int)(20 * s), 400, "Segoe MDL2 Assets"));
            var ir = new RECT(pad, 0, pad + ic, H);
            DrawTextW(dc, bell, -1, ref ir, 0x1 | 0x4 | 0x20);
            SelectObject(dc, Font((int)(14 * s), 700, "Segoe UI"));
            var tr = new RECT(pad + ic + (int)(6 * s), (int)(12 * s), okR.Left - pad / 2, H / 2 + (int)(4 * s));
            DrawTextW(dc, text, -1, ref tr, 0x4 | 0x20 | 0x800 | 0x8000);
            SelectObject(dc, Font((int)(12 * s), 400, "Segoe UI"));
            var wr = new RECT(tr.Left, H / 2 + (int)(2 * s), tr.Right, H - (int)(10 * s));
            DrawTextW(dc, when, -1, ref wr, 0x4 | 0x20 | 0x800 | 0x8000);
            SelectObject(dc, Font((int)(12 * s), 700, "Segoe UI"));
            var o1 = okR; DrawTextW(dc, okLabel, -1, ref o1, 0x1 | 0x4 | 0x20);
            var s1 = sn; DrawTextW(dc, snoozeLabel, -1, ref s1, 0x1 | 0x4 | 0x20);
            GdiFlush();
            Compose(px, W, 0, W, 0, H, bg, 1.0);
            Tint(px, W, ir.Left, ir.Right, 0, H, bg, c1.r, c1.g, c1.b);
            Tint(px, W, wr.Left, wr.Right, wr.Top, wr.Bottom, bg, Theme.Dim.r, Theme.Dim.g, Theme.Dim.b);
            Tint(px, W, okR.Left, okR.Right, okR.Top, okR.Bottom, bg, c1.r, c1.g, c1.b);
            Wash(px, W, H, okR, c1.r, c1.g, c1.b, 0.16);
            Wash(px, W, H, sn, Theme.Hi, Theme.Hi, Theme.Hi, 0.08);
            // gradient line at the top of the card
            int t = Math.Max(2, (int)(2 * s));
            for (int y = 0; y < t; y++) for (int x = 0; x < W; x++) px[y * W + x] = Grad(c1, c2, x / (double)W);
        });
    }
}

/// <summary>Small tooltip next to the mouse: says what the icon under it does.</summary>
public sealed class Tip : Layered
{
    string last = ""; POINT lastAt;
    public Tip() : base(true, true) { }

    public unsafe void Show(POINT at, string text, double s, Config c)
    {
        if (Visible && text == last && at.X == lastAt.X && at.Y == lastAt.Y) return;
        last = text; lastAt = at;
        int fontPx = (int)(12 * s), padX = (int)(9 * s), h = (int)(24 * s);
        // measure the text so the box is the right size
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr old = SelectObject(screen, Font(fontPx, 400, "Segoe UI"));
        int tw = GetTextExtentPoint32W(screen, text, text.Length, out var sz) ? sz.cx : text.Length * fontPx * 6 / 10;
        SelectObject(screen, old); ReleaseDC(IntPtr.Zero, screen);
        var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
        var r = RECT.XYWH(at.X + (int)(12 * s), at.Y + (int)(18 * s), tw + 2 * padX, h);
        Present(r, HWND_TOPMOST, (dc, px, W, H) =>
        {
            SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
            SelectObject(dc, Font(fontPx, 400, "Segoe UI"));
            var tr = new RECT(0, 0, W, H);
            DrawTextW(dc, text, -1, ref tr, 0x1 | 0x4 | 0x20 | 0x800);
            GdiFlush();
            // no border: a shade above the panel is enough to set the tooltip apart
            Compose(px, W, 0, W, 0, H, Theme.TipBg, 1.0);
        });
    }
}

/// <summary>Quick notice in the middle of the monitor ("2 · dwindle").</summary>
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
            Compose(px, W, 0, W, 0, H, Theme.Sheet(0xE0), 1.0);
        });
    }
}

/// <summary>Colors of the look (dark or glass). Text is drawn in white by GDI and recolored here.</summary>
public static class Theme
{
    public static bool Light;
    /// <summary>Light text with a soft shadow (almost colorless glass, where the background behind may be light or dark).</summary>
    public static bool Shadowed;
    /// <summary>Windows blur behind the panel: 0 none · 3 light blur · 4 acrylic (strong blur).</summary>
    public static int Blur;
    public static string Mode = "liquid";

    /// <summary>"dark", the glass themes "pearl", "frosted" and "liquid" (default), or "auto" (follows Windows' app mode).</summary>
    public static void Apply(string mode)
    {
        if (mode == "clear") mode = "frosted"; // the old "clear" theme became frosted glass
        if (mode == "light") mode = "pearl";   // the light theme is gone: the closest one is pearl glass
        if (mode == "auto")
        {
            // automatic: follows Windows' app mode (light → pearl, dark → dark)
            bool winLight = false;
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                winLight = k?.GetValue("AppsUseLightTheme") is int v && v == 1;
            }
            catch { }
            mode = winLight ? "pearl" : "dark";
        }
        if (mode is not ("dark" or "pearl" or "frosted" or "liquid")) mode = "liquid";
        Mode = mode;
        Shadowed = mode == "liquid";
        Blur = mode is "pearl" or "frosted" ? 4 : mode == "liquid" ? 3 : 0;
        Light = mode is "pearl" or "frosted";
    }

    public static bool Glass => Blur > 0;

    // glass themes: the tone sits on top of the Windows blur
    public static (byte r, byte g, byte b, byte a) Bg(byte a) => Mode switch
    {
        "pearl" => ((byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0x9C),   // pearl: milky white + diagonal sheen
        "frosted" => ((byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0x66), // frosted: 40% white over the strong blur
        "liquid" => ((byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0x14),  // liquid: almost colorless, light blur and highlights along the edges
        _ => Light ? ((byte)0xEE, (byte)0xEE, (byte)0xF0, (byte)(a * 0.80)) : ((byte)0x12, (byte)0x12, (byte)0x12, a),
    };
    /// <summary>Background of windows that show above everything (app grid, notices, alarm): in glass themes, the solid version of the same tone.</summary>
    public static (byte r, byte g, byte b, byte a) Sheet(byte a) => !Glass ? Bg(a) : Light ? ((byte)0xEE, (byte)0xEE, (byte)0xF0, (byte)(a * 0.92)) : ((byte)0x12, (byte)0x12, (byte)0x12, (byte)(a * 0.92));
    public static (byte r, byte g, byte b, byte a) TipBg => Light ? ((byte)0xF4, (byte)0xF4, (byte)0xF6, (byte)0xEC) : ((byte)0x26, (byte)0x26, (byte)0x26, (byte)0xF0);
    public static (byte r, byte g, byte b) Fg => Light ? ((byte)0x1D, (byte)0x1D, (byte)0x1F) : ((byte)0xFF, (byte)0xFF, (byte)0xFF);
    public static (byte r, byte g, byte b) Dim => Shadowed ? ((byte)0xD6, (byte)0xD6, (byte)0xD6) : Glass ? ((byte)0x5E, (byte)0x5E, (byte)0x64) : Light ? ((byte)0x86, (byte)0x86, (byte)0x8B) : ((byte)0x8C, (byte)0x8C, (byte)0x8C);
    /// <summary>Color of highlight layers (button background, line, bar): white on dark, black on light.</summary>
    public static byte Hi => Light ? (byte)0 : (byte)255;
    public static uint FgPremul(double a) => Layered.Premul(Fg.r, Fg.g, Fg.b, a);
}
