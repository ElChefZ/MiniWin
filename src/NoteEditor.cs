using System;
using System.Runtime.InteropServices;
using System.Text;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Note writing/editing box: a real Windows text box (multi-line, scrolls automatically
/// while typing, selection, copy/paste), following the theme, with Save and Cancel buttons.
/// It only closes on save or cancel — clicking outside doesn't discard what was typed.
/// </summary>
public sealed class NoteEditor
{
    const string Cls = "MiniWinNote";
    const uint WS_CHILD_U = 0x40000000, WS_VISIBLE = 0x10000000, WS_VSCROLL = 0x00200000;
    const uint ES_MULTILINE = 0x4, ES_AUTOVSCROLL = 0x40, ES_WANTRETURN = 0x1000;
    const uint WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014, WM_SETFOCUS = 0x0007, WM_SETFONT = 0x0030, WM_CTLCOLOREDIT = 0x0133;
    const uint EM_SETSEL = 0x00B1, EM_SETLIMITTEXT = 0x00C5, EM_SCROLLCARET = 0x00B7;
    // 0x00BBGGRR; follow the theme (dark or light) at the time the editor was created
    static uint ColBack => Theme.Light ? 0x00F7F5F5u : 0x00141414u;
    static uint ColEdit => Theme.Light ? 0x00FFFFFFu : 0x001C1C1Cu;
    static uint ColText => Theme.Light ? 0x001F1D1Du : 0x00F0F0F0u;
    static uint ColDim => Theme.Light ? 0x008B8686u : 0x008C8C8Cu;
    static uint ColLine => Theme.Light ? 0x00E0DEDEu : 0x002E2E2Eu;

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct PAINTSTRUCT
    {
        public IntPtr Hdc; public int Erase; public RECT Paint; public int Restore, IncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved;
    }

    [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref RECT r, IntPtr brush);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr rect, bool erase);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowTextW(IntPtr h, string text);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll")] static extern IntPtr CallWindowProcW(IntPtr prev, IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] static extern uint SetBkColor(IntPtr dc, uint color);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string? app, string? ids);

    readonly IntPtr hwnd, edit, oldEditProc;
    readonly WndProc proc, editProc; // kept so the garbage collector doesn't release them
    readonly IntPtr brBack = CreateSolidBrush(ColBack), brEdit = CreateSolidBrush(ColEdit), brLine = CreateSolidBrush(ColLine);
    IntPtr font, fontSmall;
    double s = 1;
    string title = "";
    Config c = new();
    Action<string>? done;
    RECT saveR, cancelR;
    bool open;

    public NoteEditor()
    {
        proc = Proc; editProc = EditProc;
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
            hInstance = GetModuleHandleW(null),
            hCursor = LoadCursorW(IntPtr.Zero, new IntPtr(32512)),
            lpszClassName = Cls,
        };
        RegisterClassExW(ref wc);
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW_U, Cls, "MiniWin", WS_POPUP, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        edit = CreateWindowExW(0, "EDIT", "", WS_CHILD_U | WS_VISIBLE | WS_VSCROLL | ES_MULTILINE | ES_AUTOVSCROLL | ES_WANTRETURN, 0, 0, 10, 10, hwnd, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        try { SetWindowTheme(edit, "DarkMode_Explorer", null); } catch { } // dark scrollbar
        SendMessageW(edit, EM_SETLIMITTEXT, new IntPtr(Notes.MaxLength), IntPtr.Zero);
        oldEditProc = SetWindowLongPtr(edit, -4 /*GWLP_WNDPROC*/, Marshal.GetFunctionPointerForDelegate(editProc));
    }

    public bool IsOpen => open;

    /// <summary>Opens the box in the middle of the current monitor. <paramref name="onSave"/> gets the text on save.</summary>
    public void Open(Config cfg, string caption, string text, Action<string> onSave)
    {
        c = cfg; title = caption; done = onSave;
        IntPtr fg = GetForegroundWindow();
        IntPtr hm;
        if (fg != IntPtr.Zero) hm = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
        else { GetCursorPos(out var p); hm = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST); }
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        GetMonitorInfoW(hm, ref mi);
        s = GetDpiForMonitor(hm, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1.0;
        int w = Math.Min((int)(560 * s), mi.rcMonitor.Width - (int)(40 * s)), h = Math.Min((int)(420 * s), mi.rcMonitor.Height - (int)(80 * s));
        int pad = (int)(16 * s), head = (int)(40 * s), foot = (int)(52 * s);
        font = CreateFontW(-(int)(15 * s), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5 /*CLEARTYPE*/, 0, "Segoe UI");
        fontSmall = CreateFontW(-(int)(12 * s), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        SendMessageW(edit, WM_SETFONT, font, new IntPtr(1));
        SetWindowTextW(edit, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        SetWindowPos(hwnd, HWND_TOPMOST, mi.rcMonitor.Left + (mi.rcMonitor.Width - w) / 2, mi.rcMonitor.Top + (mi.rcMonitor.Height - h) / 2, w, h, SWP_NOACTIVATE);
        SetWindowPos(edit, IntPtr.Zero, pad, head, w - 2 * pad, h - head - foot, SWP_NOZORDER | SWP_NOACTIVATE);
        int bw = (int)(96 * s), bh = (int)(30 * s), by = h - foot + (foot - bh) / 2;
        saveR = RECT.XYWH(w - pad - bw, by, bw, bh);
        cancelR = RECT.XYWH(saveR.Left - (int)(8 * s) - bw, by, bw, bh);
        open = true;
        ShowWindow(hwnd, SW_SHOWNORMAL);
        InvalidateRect(hwnd, IntPtr.Zero, true);
        WindowManager.ForceForeground(hwnd);
        SetFocus(edit);
        int len = GetWindowTextLengthW(edit);
        SendMessageW(edit, EM_SETSEL, new IntPtr(len), new IntPtr(len)); // cursor at the end of the text
        SendMessageW(edit, EM_SCROLLCARET, IntPtr.Zero, IntPtr.Zero);
    }

    void Close(bool save)
    {
        if (!open) return;
        open = false;
        string text = "";
        if (save)
        {
            int n = GetWindowTextLengthW(edit);
            var sb = new StringBuilder(n + 1);
            if (n > 0) GetWindowTextW(edit, sb, sb.Capacity);
            text = sb.ToString();
        }
        ShowWindow(hwnd, SW_HIDE);
        if (font != IntPtr.Zero) { SendMessageW(edit, WM_SETFONT, IntPtr.Zero, IntPtr.Zero); DeleteObject(font); font = IntPtr.Zero; }
        if (fontSmall != IntPtr.Zero) { DeleteObject(fontSmall); fontSmall = IntPtr.Zero; }
        var cb = done; done = null;
        if (save) try { cb?.Invoke(text); } catch (Exception e) { Log.Write("note: " + e.Message); }
    }

    public void Destroy() { DestroyWindow(hwnd); DeleteObject(brBack); DeleteObject(brEdit); DeleteObject(brLine); }

    IntPtr EditProc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            bool ctrl = KeyDown(0x11);
            if (m == WM_KEYDOWN)
            {
                int vk = w.ToInt32();
                if (vk == 0x1B) { Close(false); return IntPtr.Zero; }                                   // Esc cancels
                if (ctrl && (vk == 0x0D || vk == 'S')) { Close(true); return IntPtr.Zero; }             // Ctrl+Enter / Ctrl+S saves
                if (ctrl && vk == 'A') { SendMessageW(h, EM_SETSEL, IntPtr.Zero, new IntPtr(-1)); return IntPtr.Zero; }
            }
            // the control characters of these shortcuts don't go into the text
            if (m == WM_CHAR && (w.ToInt32() == 0x1B || (ctrl && w.ToInt32() is 0x0A or 0x13 or 0x01))) return IntPtr.Zero;
        }
        catch (Exception e) { Log.Write("note: " + e.Message); }
        return CallWindowProcW(oldEditProc, h, m, w, l);
    }

    IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            switch (m)
            {
                case WM_ERASEBKGND: return new IntPtr(1);
                case WM_PAINT: Paint(h); return IntPtr.Zero;
                case WM_SETFOCUS: SetFocus(edit); return IntPtr.Zero;
                case WM_CTLCOLOREDIT:
                    SetTextColor(w, ColText); SetBkColor(w, ColEdit);
                    return brEdit;
                case WM_LBUTTONUP:
                    {
                        long v = l.ToInt64();
                        var p = new POINT((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
                        if (saveR.Contains(p)) Close(true);
                        else if (cancelR.Contains(p)) Close(false);
                        return IntPtr.Zero;
                    }
                case WM_CLOSE: Close(false); return IntPtr.Zero;
            }
        }
        catch (Exception e) { Log.Write("note: " + e.Message); }
        return DefWindowProcW(h, m, w, l);
    }

    void Paint(IntPtr h)
    {
        IntPtr dc = BeginPaint(h, out var ps);
        try
        {
            GetClientRect(h, out var rc);
            FillRect(dc, ref rc, brBack);
            // thin outline, so the box doesn't blend into dark windows
            var top = new RECT(0, 0, rc.Right, 1); var bot = new RECT(0, rc.Bottom - 1, rc.Right, rc.Bottom);
            var lef = new RECT(0, 0, 1, rc.Bottom); var rig = new RECT(rc.Right - 1, 0, rc.Right, rc.Bottom);
            FillRect(dc, ref top, brLine); FillRect(dc, ref bot, brLine); FillRect(dc, ref lef, brLine); FillRect(dc, ref rig, brLine);
            int pad = (int)(16 * s), head = (int)(40 * s);
            SetBkMode(dc, 1);
            IntPtr old = SelectObject(dc, fontSmall);
            SetTextColor(dc, ColDim);
            var tr = new RECT(pad, 0, rc.Right - pad, head);
            DrawTextW(dc, title.ToUpper(L.Culture), -1, ref tr, 0x4 | 0x20 | 0x800);
            var hr = new RECT(pad, cancelR.Top, cancelR.Left - pad, cancelR.Bottom);
            DrawTextW(dc, L.T("Ctrl+Enter salva") + "   ·   " + L.T("Esc cancela"), -1, ref hr, 0x4 | 0x20 | 0x800 | 0x8000);
            // buttons: Cancel dimmed, Save in the active border color
            var cr = cancelR; FillRect(dc, ref cr, brEdit);
            DrawTextW(dc, L.T("Cancelar"), -1, ref cr, 0x1 | 0x4 | 0x20);
            var c1 = Config.Color(c.ActiveBorderStart);
            IntPtr brSave = CreateSolidBrush((uint)(c1.r / 4 | (c1.g / 4) << 8 | (c1.b / 4) << 16));
            var sr = saveR; FillRect(dc, ref sr, brSave); DeleteObject(brSave);
            SetTextColor(dc, (uint)(c1.r | c1.g << 8 | c1.b << 16));
            DrawTextW(dc, L.T("Salvar"), -1, ref sr, 0x1 | 0x4 | 0x20);
            SelectObject(dc, old);
        }
        finally { EndPaint(h, ref ps); }
    }
}
