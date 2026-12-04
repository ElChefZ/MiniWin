using System;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

public sealed class Tray
{
    public const uint WM_APP_TRAY = WM_APP + 10;
    public const int IdPause = 1, IdReload = 2, IdConfig = 3, IdKeys = 4, IdAutostart = 5, IdExit = 9, IdLayout = 10, IdLanguage = 20;
    NOTIFYICONDATA nid;
    readonly IntPtr hwnd;
    public readonly IntPtr Icon;

    public Tray(IntPtr hwnd)
    {
        this.hwnd = hwnd;
        Icon = LoadAppIcon();
        if (Icon == IntPtr.Zero) Icon = MakeIcon(32);
        nid = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = hwnd, uID = 1,
            uFlags = 1 | 2 | 4, uCallbackMessage = WM_APP_TRAY, hIcon = Icon,
            szTip = "MiniWin", szInfo = "", szInfoTitle = "",
        };
    }

    public void Add() => Shell_NotifyIconW(0, ref nid);
    public void Remove() => Shell_NotifyIconW(2, ref nid);
    public void SetTip(string t) { nid.szTip = t.Length > 120 ? t.Substring(0, 120) : t; Shell_NotifyIconW(1, ref nid); }

    public int ShowMenu(bool paused, LayoutKind layout, bool autostart, string language)
    {
        IntPtr m = CreatePopupMenu(), sub = CreatePopupMenu();
        foreach (LayoutKind k in Enum.GetValues(typeof(LayoutKind)))
            AppendMenuW(sub, k == layout ? 0x8u : 0u, (UIntPtr)(uint)(IdLayout + (int)k), Model.Name(k));
        AppendMenuW(m, 0x10, (UIntPtr)(ulong)sub, L.T("Layout do workspace"));
        AppendMenuW(m, paused ? 0x8u : 0u, (UIntPtr)IdPause, L.T("Pausar"));
        AppendMenuW(m, 0x800, UIntPtr.Zero, null);
        AppendMenuW(m, 0, (UIntPtr)IdKeys, L.T("Atalhos…"));
        AppendMenuW(m, 0, (UIntPtr)IdConfig, L.T("Abrir config.json"));
        AppendMenuW(m, 0, (UIntPtr)IdReload, L.T("Recarregar config"));
        IntPtr lang = CreatePopupMenu();
        for (int i = 0; i < L.Codes.Length; i++)
            AppendMenuW(lang, L.Codes[i] == language ? 0x8u : 0u, (UIntPtr)(uint)(IdLanguage + i), i == 0 ? L.T(L.Names[0]) : L.Names[i]);
        AppendMenuW(m, 0x10, (UIntPtr)(ulong)lang, L.T("Idioma"));
        AppendMenuW(m, autostart ? 0x8u : 0u, (UIntPtr)IdAutostart, L.T("Iniciar com o Windows"));
        AppendMenuW(m, 0x800, UIntPtr.Zero, null);
        AppendMenuW(m, 0, (UIntPtr)IdExit, L.T("Sair (restaura as janelas)"));
        GetCursorPos(out var p);
        SetForegroundWindow(hwnd);
        int id = TrackPopupMenu(m, 0x100 | 0x2, p.X, p.Y, 0, hwnd, IntPtr.Zero);
        PostMessageW(hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(m);
        return id;
    }

    /// <summary>Logo do MiniWin (gato CleanWinVista sobre os tiles) embutido no .exe via ApplicationIcon (recurso Win32 32512).</summary>
    static IntPtr LoadAppIcon()
    {
        int cx = GetSystemMetrics(49), cy = GetSystemMetrics(50); // SM_CXSMICON / SM_CYSMICON (acompanha o DPI)
        try { return LoadImageW(GetModuleHandleW(null), (IntPtr)32512, 1 /*IMAGE_ICON*/, cx, cy, 0); }
        catch { return IntPtr.Zero; }
    }

    /// <summary>Fallback: ícone 2x2 de blocos com o gradiente ciano→verde do Omarchy.</summary>
    static unsafe IntPtr MakeIcon(int s)
    {
        var bi = new BITMAPINFO();
        bi.bmiHeader.biSize = 40; bi.bmiHeader.biWidth = s; bi.bmiHeader.biHeight = -s; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
        IntPtr dc = GetDC(IntPtr.Zero);
        IntPtr color = CreateDIBSection(dc, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
        ReleaseDC(IntPtr.Zero, dc);
        uint* px = (uint*)bits;
        int gap = 2, half = (s - gap * 3) / 2;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                bool inX = (x >= gap && x < gap + half) || (x >= gap * 2 + half && x < gap * 2 + half * 2);
                bool inY = (y >= gap && y < gap + half) || (y >= gap * 2 + half && y < gap * 2 + half * 2);
                if (!inX || !inY) { px[y * s + x] = 0; continue; }
                double t = (x + y) / (2.0 * s);
                byte r = (byte)(0x33 + (0x00 - 0x33) * t), g = (byte)(0xcc + (0xff - 0xcc) * t), b = (byte)(0xff + (0x99 - 0xff) * t);
                px[y * s + x] = 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
            }
        IntPtr mask = CreateBitmap(s, s, 1, 1, IntPtr.Zero);
        var ii = new ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask };
        IntPtr icon = CreateIconIndirect(ref ii);
        DeleteObject(color); DeleteObject(mask);
        return icon;
    }
}
