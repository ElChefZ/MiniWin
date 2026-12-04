using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Núcleo do MiniWin: rastreia janelas, mantém workspaces 1-10 por monitor (como
/// default/hypr/monitor-workspaces.lua do Omarchy) e aplica os layouts.
/// Workspaces fora de vista são escondidos com ShowWindow(SW_HIDE) e restaurados ao sair.
/// </summary>
public sealed class WindowManager
{
    public Config C;
    readonly IntPtr msgWnd;
    public readonly List<Monitor> Monitors = new();
    readonly Dictionary<IntPtr, MWindow> windows = new();
    readonly List<MWindow> scratch = new(), qcon = new();
    bool scratchShown, qconShown;
    Monitor? specialMon;
    Monitor activeMon = null!;
    Border border = null!;
    Osd osd = null!;
    readonly Dictionary<Tile, GroupBar> bars = new();
    public bool Paused;
    readonly Dictionary<IntPtr, int> pending = new();
    DateTime qconPendingUntil = DateTime.MinValue;
    int savedWidth = -1, cascade;
    bool hiddenDirty;
    readonly Dictionary<Workspace, long> verify = new();
    IntPtr lastActiveDwm;
    readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
    List<Regex> floatRules = new();

    // arraste com Win + mouse
    MWindow? dragW; bool dragResize; POINT dragStart; RECT dragRect, dragCur;
    // arraste pela barra de título (sistema)
    MWindow? sysMoveW; RECT sysMoveRect;

    public const int TimerTick = 1, TimerOsd = 2, TimerBorder = 3;
    // borda da janela ativa: aparece ao alternar e some depois de C.BorderSeconds
    IntPtr borderFor; bool borderExpired;
    static string HiddenFile => Path.Combine(Config.Dir, "hidden.json");
    static string StateFile => Path.Combine(Config.Dir, "state.json");

    public WindowManager(Config c, IntPtr msg) { C = c; msgWnd = msg; CompileRules(); }

    void CompileRules()
    {
        floatRules = new();
        foreach (var r in C.FloatRules)
            try { floatRules.Add(new Regex(r, RegexOptions.IgnoreCase | RegexOptions.Compiled)); } catch { Log.Write("regex inválida: " + r); }
    }

    // ======================================================================= início / fim
    public void Start()
    {
        border = new Border();
        osd = new Osd();
        ApplyTaskbar();
        BuildMonitors();
        LoadState();
        RecoverHidden();
        activeMon = MonitorAtCursor();
        ManageExisting();
        foreach (var m in Monitors) Arrange(m.Current);
        var fg = GetForegroundWindow();
        if (windows.TryGetValue(fg, out var fw) && fw.Ws != null) activeMon = fw.Ws.Mon;
        OnFocus(fg);
        SetTimer(msgWnd, (UIntPtr)TimerTick, 60, IntPtr.Zero);
    }

    void ManageExisting()
    {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { list.Add(h); return true; }, IntPtr.Zero);
        list.Reverse(); // de baixo para cima: a janela do topo vira a mais recente
        foreach (var h in list) Manage(h, true);
    }

    public void Shutdown()
    {
        foreach (var w in windows.Values) Release(w);
        windows.Clear();
        border.Hide();
        foreach (var b in bars.Values) b.Destroy();
        bars.Clear();
        osd.Hide();
        ShowDock();
        ShowTaskbar(true);
        try { File.Delete(HiddenFile); } catch { }
        SaveState();
    }

    void Release(MWindow w)
    {
        if (w.HiddenByUs) { w.HiddenByUs = false; ShowWindowAsync(w.Hwnd, SW_SHOWNA); }
        if (w.Popped || w.Special != null) SetWindowPos(w.Hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
        EndMini(w);
        EnsureOnScreen(w);
        ResetDecor(w);
    }

    public void TogglePause()
    {
        Paused = !Paused;
        if (Paused)
        {
            foreach (var w in windows.Values) if (w.HiddenByUs) { Show(w); }
            foreach (var w in windows.Values.ToList()) { EndMini(w); EnsureOnScreen(w); }
            border.Hide();
            foreach (var b in bars.Values) b.Hide();
            ShowDock();
            ApplyTaskbar();
            Osd("MiniWin pausado");
        }
        else
        {
            ApplyTaskbar();
            BuildMonitors();
            ManageExisting();
            foreach (var m in Monitors) Arrange(m.Current);
            foreach (var m in Monitors) foreach (var ws in m.Ws) if (!ws.IsVisible) Arrange(ws);
            Osd("MiniWin ativo");
        }
    }

    // ======================================================================= área total (F11)
    static readonly string[] TaskbarClasses = { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };
    long taskbarCheck;

    static void ShowTaskbar(bool show)
    {
        foreach (var cls in TaskbarClasses)
            for (IntPtr h = FindWindowExW(IntPtr.Zero, IntPtr.Zero, cls, null); h != IntPtr.Zero; h = FindWindowExW(IntPtr.Zero, h, cls, null))
                if (IsWindowVisible(h) != show) ShowWindow(h, show ? SW_SHOWNA : SW_HIDE);
    }

    /// <summary>Esconde a barra de tarefas enquanto a área total está ligada e o MiniWin ativo.</summary>
    void ApplyTaskbar() => ShowTaskbar(!(C.FullArea && !Paused));

    public void SetLanguage(string code)
    {
        C.Language = code;
        C.Save();
        L.Init(code);
        Reloaded?.Invoke();
        UpdateTip();
        Osd(L.Lang == "en" ? "English" : L.Lang == "es" ? "Español" : "Português (Brasil)");
    }

    public void ToggleFullArea()
    {
        C.FullArea = !C.FullArea;
        C.Save();
        ApplyTaskbar();
        BuildMonitors();
        ArrangeAll();
        Reloaded?.Invoke();
        Osd(C.FullArea ? "Área total: ligada" : "Área total: desligada");
    }

    // ======================================================================= dock (some ao clicar numa janela)
    readonly List<IntPtr> dockHidden = new();
    RECT dockRect;

    bool IsDock(IntPtr h)
    {
        if (h == IntPtr.Zero) return false;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == 0 || pid == ownPid) return false;
        try
        {
            string n = Process.GetProcessById((int)pid).ProcessName;
            return C.DockProcesses.Any(d => d.Equals(n, StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    void HideDock()
    {
        // DESLIGADO: a dock (CleanWinVista) é WinUI e perde o conteúdo quando outra aplicação a
        // esconde com SW_HIDE (ficava só a barra, sem os itens). Esconder a dock é função dela
        // mesma (modo Auto-ocultar / Inteligente nas configurações da dock).
        return;
#pragma warning disable CS0162
        if (dockHidden.Count > 0) return;
        var found = new List<IntPtr>();
        EnumWindows((h, l) => { if (IsWindowVisible(h) && IsDock(h)) found.Add(h); return true; }, IntPtr.Zero);
        if (found.Count == 0) return;
        dockRect = default;
        foreach (var h in found)
        {
            GetWindowRect(h, out var r);
            if (!r.IsEmpty && (dockRect.IsEmpty || (long)r.Width * r.Height > (long)dockRect.Width * dockRect.Height)) dockRect = r;
            ShowWindowAsync(h, SW_HIDE);
        }
        dockHidden.AddRange(found);
        hiddenDirty = true;
#pragma warning restore CS0162
    }

    void ShowDock()
    {
        if (dockHidden.Count == 0) return;
        foreach (var h in dockHidden) if (IsWindow(h)) ShowWindowAsync(h, SW_SHOWNA);
        dockHidden.Clear();
        hiddenDirty = true;
    }

    /// <summary>Chamado a cada clique do mouse, em qualquer lugar da tela.</summary>
    public void OnClick(POINT p)
    {
        if (Paused || !C.HideDockOnClick) return;
        IntPtr h = GetAncestor(WindowFromPoint(p), GA_ROOT);
        if (h == IntPtr.Zero) return;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == ownPid || IsDock(h)) return;                     // botão Atalhos, miniatura ou a própria dock
        string cls = ClassName(h);
        if (cls is "Progman" or "WorkerW") { ShowDock(); return; }  // clique no desktop: a dock volta
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return;
        HideDock();
    }

    /// <summary>Com a dock escondida, encostar o mouse na borda da tela onde ela fica traz ela de volta.</summary>
    void DockReveal()
    {
        if (dockHidden.Count == 0 || dockRect.IsEmpty || KeyDown(0x01)) return;
        GetCursorPos(out var p);
        var m = MonitorAt(dockRect.Center).Bounds;
        int dB = m.Bottom - dockRect.Bottom, dT = dockRect.Top - m.Top, dL = dockRect.Left - m.Left, dR = m.Right - dockRect.Right;
        int min = Math.Min(Math.Min(dB, dT), Math.Min(dL, dR));
        bool hit =
            min == dB ? p.Y >= m.Bottom - 2 && p.X >= dockRect.Left && p.X < dockRect.Right :
            min == dT ? p.Y <= m.Top + 1 && p.X >= dockRect.Left && p.X < dockRect.Right :
            min == dL ? p.X <= m.Left + 1 && p.Y >= dockRect.Top && p.Y < dockRect.Bottom :
                        p.X >= m.Right - 2 && p.Y >= dockRect.Top && p.Y < dockRect.Bottom;
        if (hit) ShowDock();
    }

    public event Action? Reloaded;

    public void Reload()
    {
        C = Config.Load();
        L.Init(C.Language);
        Reloaded?.Invoke();
        CompileRules();
        Input.Rebuild(C);
        ApplyTaskbar();
        BuildMonitors();
        foreach (var w in windows.Values) ApplyDecor(w);
        ArrangeAll();
        Osd("Config recarregada");
    }

    // ======================================================================= monitores
    void BuildMonitors()
    {
        var found = new List<(IntPtr h, MONITORINFOEX mi)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT r, IntPtr l) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (GetMonitorInfoW(h, ref mi)) found.Add((h, mi));
            return true;
        }, IntPtr.Zero);
        found.Sort((a, b) => a.mi.rcMonitor.Left != b.mi.rcMonitor.Left ? a.mi.rcMonitor.Left.CompareTo(b.mi.rcMonitor.Left) : a.mi.rcMonitor.Top.CompareTo(b.mi.rcMonitor.Top));

        var old = Monitors.ToList();
        var next = new List<Monitor>();
        foreach (var (h, mi) in found)
        {
            var m = old.FirstOrDefault(o => o.Device == mi.szDevice);
            if (m == null)
            {
                m = new Monitor { Device = mi.szDevice };
                for (int i = 0; i < 10; i++) m.Ws[i] = new Workspace(m, i, C.DefaultLayoutKind) { MasterRatio = C.MasterRatio };
            }
            m.HMon = h; m.Bounds = mi.rcMonitor;
            m.Work = C.FullArea ? mi.rcMonitor : mi.rcWork; // área total: a tela inteira, como F11
            m.Scale = GetDpiForMonitor(h, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1.0;
            next.Add(m);
        }
        if (next.Count == 0) return;
        Monitors.Clear(); Monitors.AddRange(next);

        // monitores desconectados: as janelas vão para o mesmo número de workspace do 1º monitor
        foreach (var gone in old.Where(o => !next.Contains(o)))
            for (int i = 0; i < 10; i++)
                foreach (var w in gone.Ws[i].All.Concat(gone.Ws[i].Minimized).ToList())
                {
                    bool fl = w.Floating && !w.FloatedByMode, mn = w.Minimized;
                    Detach(w);
                    if (mn) { w.Ws = next[0].Ws[i]; next[0].Ws[i].Minimized.Add(w); continue; }
                    if (fl) w.FloatRect = Translate(w.FloatRect, gone.Work, next[0].Work);
                    Attach(w, next[0].Ws[i], null, fl);
                }
        if (activeMon == null || !Monitors.Contains(activeMon)) activeMon = Monitors[0];
    }

    public void OnDisplayChange()
    {
        BuildMonitors();
        ArrangeAll();
    }

    Monitor MonitorAt(POINT p)
    {
        var h = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
        return Monitors.FirstOrDefault(m => m.HMon == h) ?? Monitors[0];
    }

    Monitor MonitorAtCursor() { GetCursorPos(out var p); return MonitorAt(p); }

    Monitor MonitorOfWindow(IntPtr h)
    {
        var hm = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
        return Monitors.FirstOrDefault(m => m.HMon == hm) ?? activeMon ?? Monitors[0];
    }

    Monitor? MonitorInDir(Monitor from, Dir d) =>
        Layouts.Geo(from.Bounds, Monitors.Where(m => m != from).Select(m => (m, m.Bounds)), d);

    static RECT Translate(RECT r, RECT from, RECT to)
    {
        int x = to.Left + (r.Left - from.Left), y = to.Top + (r.Top - from.Top);
        x = Compat.Clamp(x, to.Left, Math.Max(to.Left, to.Right - r.Width));
        y = Compat.Clamp(y, to.Top, Math.Max(to.Top, to.Bottom - r.Height));
        return RECT.XYWH(x, y, Math.Min(r.Width, to.Width), Math.Min(r.Height, to.Height));
    }

    // ======================================================================= gestão de janelas
    bool IsManageable(IntPtr h, out string cls, out string proc)
    {
        cls = ""; proc = "";
        if (!IsWindow(h) || !IsWindowVisible(h)) return false;
        if (GetAncestor(h, GA_ROOT) != h) return false;
        if (border.Owns(h) || h == msgWnd) return false;
        long st = Style(h), ex = ExStyle(h);
        if ((st & WS_CHILD) != 0) return false;
        bool app = (ex & WS_EX_APPWINDOW) != 0;
        if ((ex & WS_EX_TOOLWINDOW) != 0 && !app) return false;
        if ((ex & WS_EX_NOACTIVATE) != 0) return false;
        if (GetWindow(h, GW_OWNER) != IntPtr.Zero && !app) return false;
        if ((st & WS_CAPTION) != WS_CAPTION && (st & WS_THICKFRAME) == 0 && !knownTiled.Contains(h)) return false;
        if (Cloaked(h)) return false;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == ownPid) return false;
        cls = ClassName(h);
        if (C.IgnoreClasses.Contains(cls)) return false;
        if (IsDock(h)) return false;
        if (string.IsNullOrWhiteSpace(Title(h))) return false;
        string pn;
        try { pn = Process.GetProcessById((int)pid).ProcessName; } catch { pn = ""; }
        proc = pn;
        if (C.IgnoreProcesses.Any(p => p.Equals(pn, StringComparison.OrdinalIgnoreCase))) return false;
        var r = VisRect(h);
        if (r.Width < 40 || r.Height < 40) return false;
        return true;
    }

    bool ShouldFloat(MWindow w)
    {
        long st = Style(w.Hwnd);
        if ((st & WS_THICKFRAME) == 0) return true;   // sem borda de redimensionar: tamanho fixo
        if ((st & 0x00010000L) == 0) return true;     // sem botão de maximizar: diálogo/tela de login (ex.: entrada da Steam)
        // o próprio app diz que não cresce: tamanho máximo igual ao mínimo, ou menor que meia tela
        var wk = MonitorOfWindow(w.Hwnd).Work;
        if (w.MaxW > 0 && (w.MaxW <= w.MinW + 4 || w.MaxW < wk.Width * 45 / 100)) return true;
        if (w.MaxH > 0 && (w.MaxH <= w.MinH + 4 || w.MaxH < wk.Height * 45 / 100)) return true;
        string t = Title(w.Hwnd);
        return floatRules.Any(r => r.IsMatch(w.Class) || r.IsMatch(w.Process) || r.IsMatch(t));
    }

    MWindow? Manage(IntPtr h, bool initial)
    {
        if (windows.ContainsKey(h) || !IsManageable(h, out var cls, out var proc)) return null;
        var w = new MWindow(h) { Class = cls, Process = proc };
        windows[h] = w;
        ApplyDecor(w);
        int dm = (int)Math.Round(7 * MonitorOfWindow(h).Scale);
        w.Ml = w.Mr = w.Mb = dm; w.Mt = 0;
        CacheMargins(w);
        QueryMin(w);

        if (!initial && DateTime.Now < qconPendingUntil)
        {
            qconPendingUntil = DateTime.MinValue;
            if (IsZoomed(h)) ShowWindow(h, SW_RESTORE);
            w.Special = qcon; w.Floating = true; qcon.Add(w);
            qconShown = true; specialMon = activeMon;
            ShowSpecial(qcon);
            return w;
        }

        var mon = initial ? MonitorOfWindow(h) : activeMon;
        var ws = mon.Current;
        if (IsIconic(h))
        {
            w.Minimized = true; w.WasFloat = ShouldFloat(w); w.Ws = ws; ws.Minimized.Add(w);
            return w;
        }
        // já esteve encaixada (ex.: voltou do F11 sem moldura): continua no layout
        bool fl = !knownTiled.Contains(h) && ShouldFloat(w);
        if (fl)
        {
            w.FloatRect = VisRect(h); w.HasFloatRect = true;
            if (!initial) w.FloatRect = Center(w.FloatRect, mon.Work);
        }
        else if (IsZoomed(h)) ShowWindow(h, SW_RESTORE);
        Attach(w, ws, ws.Focused?.Tile, fl, placeNew: !initial);
        if (!initial)
        {
            Arrange(ws);
            if (GetForegroundWindow() == h) { ws.Touch(w); UpdateBorder(); }
        }
        else ws.Touch(w);
        return w;
    }

    readonly HashSet<IntPtr> knownTiled = new();

    void Unmanage(MWindow w, bool destroyed)
    {
        if (destroyed) knownTiled.Remove(w.Hwnd);
        bool wasFocused = w.Ws?.Focused == w;
        var src = Detach(w);
        windows.Remove(w.Hwnd);
        if (!destroyed) Release(w);
        if (src != null)
        {
            Arrange(src);
            if (wasFocused && src.IsVisible && src.Focused != null) Focus(src.Focused, warp: false);
        }
        UpdateBorder();
    }

    /// <summary>Tira a janela de qualquer lugar (bloco, flutuantes, minimizadas, especiais).</summary>
    Workspace? Detach(MWindow w)
    {
        var ws = w.Ws;
        if (w.Special != null)
        {
            SetWindowPos(w.Hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
            w.Special.Remove(w); w.Special = null;
        }
        if (ws != null)
        {
            if (w.Tile != null) RemoveFromTile(w);
            ws.Floating.Remove(w);
            ws.Minimized.Remove(w);
            ws.Mru.Remove(w);
            if (ws.Focused == w) { w.Ws = null; ws.Focused = ws.Fallback(); }
        }
        w.Ws = null; w.Floating = false; w.FloatedByMode = false; w.Minimized = false;
        return ws;
    }

    void Attach(MWindow w, Workspace ws, Tile? after, bool asFloat, bool placeNew = false)
    {
        w.Ws = ws;
        if (asFloat || ws.Layout == LayoutKind.Floating)
        {
            w.Floating = true;
            w.FloatedByMode = !asFloat;
            if (w.FloatedByMode && (placeNew || !w.HasFloatRect)) { w.FloatRect = PlaceRect(ws.Mon); w.HasFloatRect = true; }
            else if (!w.HasFloatRect) { w.FloatRect = PlaceRect(ws.Mon); w.HasFloatRect = true; }
            ws.Floating.Add(w);
        }
        else AddTiled(ws, w, after);
    }

    void AddTiled(Workspace ws, MWindow w, Tile? after)
    {
        var t = new Tile();
        t.Members.Add(w);
        w.Tile = t; w.Ws = ws; w.Floating = false; w.FloatedByMode = false;
        knownTiled.Add(w.Hwnd);
        Layouts.Insert(ws, t, after, ws.Layout == LayoutKind.Master && C.NewIsMaster);
    }

    void RemoveFromTile(MWindow w)
    {
        var t = w.Tile!; var ws = w.Ws!;
        EndMini(w);
        int i = t.Members.IndexOf(w);
        t.Members.Remove(w);
        w.Tile = null;
        if (t.Members.Count == 0)
        {
            Layouts.Remove(ws, t);
            if (bars.Remove(t, out var b)) b.Destroy();
        }
        else if (i < t.Active || t.Active >= t.Members.Count) t.Active = Math.Max(0, t.Active - 1);
    }

    // ======================================================================= decoração DWM
    static int Colorref((byte r, byte g, byte b, byte a) c) => c.r | (c.g << 8) | (c.b << 16);

    void ApplyDecor(MWindow w)
    {
        int corner = C.Rounding == 0 ? 1 : 0; // DWMWCP_DONOTROUND
        DwmSetWindowAttribute(w.Hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        int col = Colorref(Config.Color(C.InactiveBorder));
        DwmSetWindowAttribute(w.Hwnd, DWMWA_BORDER_COLOR, ref col, 4);
    }

    static void ResetDecor(MWindow w)
    {
        int corner = 0, col = unchecked((int)0xFFFFFFFF);
        DwmSetWindowAttribute(w.Hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        DwmSetWindowAttribute(w.Hwnd, DWMWA_BORDER_COLOR, ref col, 4);
    }

    void SetActiveDwm(IntPtr h)
    {
        if (h == lastActiveDwm) return;
        if (lastActiveDwm != IntPtr.Zero && windows.ContainsKey(lastActiveDwm))
        {
            int ci = Colorref(Config.Color(C.InactiveBorder));
            DwmSetWindowAttribute(lastActiveDwm, DWMWA_BORDER_COLOR, ref ci, 4);
        }
        if (h != IntPtr.Zero)
        {
            // mesma cor discreta da inativa: a borda colorida é a nossa, desenhada por fora.
            // (com a cor viva aqui, o Windows pintava de ciano as áreas que o app não desenhava)
            int ca = Colorref(Config.Color(C.InactiveBorder));
            DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref ca, 4);
        }
        lastActiveDwm = h;
    }

    // ======================================================================= posicionamento
    static void CacheMargins(MWindow w)
    {
        if (!IsWindowVisible(w.Hwnd) || IsIconic(w.Hwnd) || IsZoomed(w.Hwnd)) return;
        GetWindowRect(w.Hwnd, out var wr);
        var fr = VisRect(w.Hwnd);
        int ml = fr.Left - wr.Left, mt = fr.Top - wr.Top, mr = wr.Right - fr.Right, mb = wr.Bottom - fr.Bottom;
        if (ml is >= 0 and <= 40 && mt is >= 0 and <= 40 && mr is >= 0 and <= 40 && mb is >= 0 and <= 40)
        { w.Ml = ml; w.Mt = mt; w.Mr = mr; w.Mb = mb; }
    }

    /// <summary>Pergunta ao app o menor tamanho que ele aceita (WM_GETMINMAXINFO).</summary>
    void QueryMin(MWindow w)
    {
        var mm = new MINMAXINFO { ptMinTrackSize = new POINT(GetSystemMetrics(34), GetSystemMetrics(35)), ptMaxTrackSize = new POINT(32000, 32000) };
        if (SendMessageTimeoutW(w.Hwnd, 0x24, IntPtr.Zero, ref mm, 0x2, 80, out _) == IntPtr.Zero) return;
        int mw = mm.ptMinTrackSize.X - w.Ml - w.Mr, mh = mm.ptMinTrackSize.Y - w.Mt - w.Mb;
        if (mw > 0 && mw < 8000) w.MinW = Math.Max(w.MinW, mw);
        if (mh > 0 && mh < 8000) w.MinH = Math.Max(w.MinH, mh);
        int xw = mm.ptMaxTrackSize.X - w.Ml - w.Mr, xh = mm.ptMaxTrackSize.Y - w.Mt - w.Mb;
        w.MaxW = xw > 0 && xw < 20000 ? xw : 0;
        w.MaxH = xh > 0 && xh < 20000 ? xh : 0;
    }

    /// <summary>Área onde as janelas podem ficar: a área de trabalho menos o gap externo e a borda.</summary>
    RECT Safe(Monitor m) => m.Work.Shrink(m.Px(C.GapsOut)); // a borda é desenhada por dentro da janela: não reserva espaço

    /// <summary>Encolhe e desloca o retângulo para caber inteiro dentro de <paramref name="area"/>.</summary>
    static RECT Fit(RECT r, RECT area)
    {
        int w = Math.Min(r.Width, area.Width), h = Math.Min(r.Height, area.Height);
        int x = Compat.Clamp(r.Left, area.Left, area.Right - w), y = Compat.Clamp(r.Top, area.Top, area.Bottom - h);
        return RECT.XYWH(x, y, w, h);
    }

    /// <summary>Posiciona a janela para que a área VISÍVEL ocupe exatamente <paramref name="vis"/>.</summary>
    void Place(MWindow w, RECT vis, IntPtr? z = null)
    {
        if (vis.IsEmpty) return;
        w.Placed = vis;
        if (IsZoomed(w.Hwnd)) ShowWindow(w.Hwnd, SW_RESTORE);
        // As margens NÃO são medidas aqui: enquanto a janela ainda está se redimensionando
        // (navegadores demoram a redesenhar), a medida sai errada e ela vai parar no lugar errado.
        var target = new RECT(vis.Left - w.Ml, vis.Top - w.Mt, vis.Right + w.Mr, vis.Bottom + w.Mb);
        GetWindowRect(w.Hwnd, out var cur);
        if (z == null && cur.Same(target)) return;
        uint fl = SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS | (z == null ? SWP_NOZORDER : 0);
        SetWindowPos(w.Hwnd, z ?? IntPtr.Zero, target.Left, target.Top, target.Width, target.Height, fl);
    }

    /// <summary>Repete o último posicionamento mesmo que o Windows diga que a janela já está lá.</summary>
    void ForcePlace(MWindow w)
    {
        var vis = w.Placed;
        if (vis.IsEmpty) return;
        if (IsZoomed(w.Hwnd)) ShowWindow(w.Hwnd, SW_RESTORE);
        SetWindowPos(w.Hwnd, IntPtr.Zero, vis.Left - w.Ml, vis.Top - w.Mt, vis.Width + w.Ml + w.Mr, vis.Height + w.Mt + w.Mb,
            SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_NOZORDER | SWP_ASYNCWINDOWPOS | 0x20 /*FRAMECHANGED*/);
        RedrawWindow(w.Hwnd, IntPtr.Zero, IntPtr.Zero, 0x1 | 0x4 | 0x80 | 0x400); // INVALIDATE|ERASE|ALLCHILDREN|FRAME
    }

    void Show(MWindow w)
    {
        if (!w.HiddenByUs) return;
        w.HiddenByUs = false; w.LastOpTick = Compat.Tick; hiddenDirty = true;
        ShowWindowAsync(w.Hwnd, SW_SHOWNOACTIVATE);
    }

    void Hide(MWindow w)
    {
        if (w.HiddenByUs) return;
        w.HiddenByUs = true; w.LastOpTick = Compat.Tick; hiddenDirty = true;
        if (minis.TryGetValue(w, out var mv)) mv.Hide();
        ShowWindowAsync(w.Hwnd, SW_HIDE);
    }

    static RECT Center(RECT r, RECT area)
    {
        int w = Math.Min(r.Width, area.Width), h = Math.Min(r.Height, area.Height);
        return RECT.XYWH(area.Center.X - w / 2, area.Center.Y - h / 2, w, h);
    }

    /// <summary>Mesmo cálculo de place() em workspace-modes.lua: 64% x 68% (máx 1100x760 lógicos), em cascata.</summary>
    RECT PlaceRect(Monitor m)
    {
        double s = m.Scale;
        int wl = (int)(m.Work.Width / s), hl = (int)(m.Work.Height / s);
        int w = (int)(Math.Min(1100, Math.Floor(wl * 0.64)) * s), h = (int)(Math.Min(760, Math.Floor(hl * 0.68)) * s);
        cascade = (cascade + 1) % 5;
        int off = (int)((cascade * 24 - 48) * s);
        return Fit(RECT.XYWH(m.Work.Center.X - w / 2 + off, m.Work.Center.Y - h / 2 + off, w, h), Safe(m));
    }

    RECT QconRect(Monitor m)
    {
        int g = m.Px(C.GapsOut);
        return new RECT(m.Work.Left + g, m.Work.Top + g, m.Work.Right - g, m.Work.Top + g + (int)(m.Work.Height * C.QconsoleHeight));
    }

    /// <summary>Área útil de uma janela dentro do bloco (sem gap, borda e barra de abas).</summary>
    RECT Inner(Tile t, Monitor m)
    {
        var r = t.Rect.Shrink(m.Px(C.GapsIn));
        if (t.IsGroup) r = new RECT(r.Left, r.Top + m.Px(C.GroupbarHeight) + m.Px(2), r.Right, r.Bottom);
        return r;
    }

    bool Fits(MWindow w, Tile t, Monitor m)
    {
        if (w.Fs != FsMode.None || (w.Pseudo && w.PseudoW > 0)) return true;
        var r = Inner(t, m);
        return w.MinW <= r.Width + 2 && w.MinH <= r.Height + 2;
    }

    // ======================================================================= miniaturas
    readonly Dictionary<MWindow, MiniView> minis = new();

    int ParkX() => Monitors.Min(m => m.Bounds.Left) - 400;

    /// <summary>
    /// A janela não aceita encolher até o espaço <paramref name="vr"/>: mostra ali uma miniatura ao
    /// vivo dela e guarda a janela real fora da tela. O layout continua igual e nada se sobrepõe.
    /// </summary>
    bool ShowMini(MWindow w, RECT vr, RECT safe)
    {
        if (!minis.TryGetValue(w, out var mv))
        {
            var ww = w;
            minis[w] = mv = new MiniView(() => MiniClicked(ww));
        }
        if (!mv.Show(vr, w.Hwnd))
        {
            mv.Destroy(); minis.Remove(w);
            Log.Write("miniatura recusada pelo DWM: " + w.Process);
            return false;
        }
        if (!w.Mini) { w.Mini = true; hiddenDirty = true; }
        w.MiniRect = vr;
        int pw = Math.Min(Math.Max(w.MinW, vr.Width), safe.Width), ph = Math.Min(Math.Max(w.MinH, vr.Height), safe.Height);
        Place(w, RECT.XYWH(ParkX() - pw, safe.Top, pw, ph));
        return true;
    }

    void EndMini(MWindow w)
    {
        if (minis.TryGetValue(w, out var mv)) { mv.Destroy(); minis.Remove(w); }
        if (w.Mini) { w.Mini = false; hiddenDirty = true; }
    }

    /// <summary>Clique na miniatura: a janela vai para a área grande.</summary>
    void MiniClicked(MWindow w)
    {
        if (Paused || w.Ws == null || w.Tile == null) return;
        Focus(w, false);
        Promote(w, false);
    }

    /// <summary>Traz de volta para a tela uma janela que estava guardada fora dela.</summary>
    void EnsureOnScreen(MWindow w)
    {
        if (!IsWindow(w.Hwnd) || Monitors.Count == 0) return;
        GetWindowRect(w.Hwnd, out var r);
        if (r.Right > Monitors.Min(m => m.Bounds.Left) + 40) return;
        var f = Fit(Center(r, Monitors[0].Work), Monitors[0].Work);
        SetWindowPos(w.Hwnd, IntPtr.Zero, f.Left, f.Top, f.Width, f.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
    }

    public void ArrangeAll()
    {
        foreach (var m in Monitors) foreach (var ws in m.Ws) Arrange(ws);
    }

    void Arrange(Workspace ws)
    {
        if (Paused) return;
        if (!ws.IsVisible)
        {
            foreach (var w in ws.All) Hide(w);
            foreach (var t in ws.Tiles) if (bars.TryGetValue(t, out var b)) b.Hide();
            return;
        }
        var m = ws.Mon;
        int gIn = m.Px(C.GapsIn), gOut = m.Px(C.GapsOut), bs = m.Px(C.BorderSize);
        var inner = m.Work.Shrink(gOut - gIn);
        var safe = Safe(m);
        int pad = 2 * gIn;
        foreach (var t in ws.Tiles)
        {
            var cw = t.Current;
            bool fixedSize = cw.Fs != FsMode.None || (cw.Pseudo && cw.PseudoW > 0);
            if (!C.RespectMinSize) { t.MinW = t.MinH = 1; continue; } // padrão fixo de layout
            t.MinW = Math.Min(inner.Width, (fixedSize ? 1 : cw.MinW) + pad);
            t.MinH = Math.Min(inner.Height, (fixedSize ? 1 : cw.MinH) + pad + (t.IsGroup ? m.Px(C.GroupbarHeight) + m.Px(2) : 0));
        }
        if (ws.Layout != LayoutKind.Floating) Layouts.Arrange(ws, inner, C);
        verify[ws] = Compat.Tick + 300;
        var fsWin = ws.All.FirstOrDefault(x => x.Fs != FsMode.None);

        foreach (var t in ws.Tiles)
        {
            var r = t.Rect.Shrink(gIn);
            bool showBar = t.IsGroup && t.Visible && ws.Layout != LayoutKind.Floating && (fsWin == null || fsWin.Tile != t);
            if (showBar)
            {
                int bh = m.Px(C.GroupbarHeight);
                var barR = new RECT(r.Left, r.Top, r.Right, r.Top + bh);
                r = new RECT(r.Left, r.Top + bh + m.Px(2), r.Right, r.Bottom);
                if (!bars.TryGetValue(t, out var bar))
                {
                    var tt = t;
                    bars[t] = bar = new GroupBar(i => GroupActivate(tt, i));
                }
                bar.Show(barR, t.Members.Select(x => Title(x.Hwnd)).ToList(), t.Active, C, m.Scale, t.Current.Hwnd);
            }
            else if (bars.TryGetValue(t, out var bar)) bar.Hide();

            foreach (var w in t.Members)
            {
                if (w != t.Current || !t.Visible) { Hide(w); continue; }
                Show(w);
                if (w.Fs != FsMode.None) { EndMini(w); Place(w, FsRect(w, t), HWND_TOP); continue; }
                var vr = r;
                if (w.Pseudo && w.PseudoW > 0)
                {
                    int pw = Math.Min(w.PseudoW, vr.Width), ph = Math.Min(w.PseudoH, vr.Height);
                    vr = RECT.XYWH(vr.Center.X - pw / 2, vr.Center.Y - ph / 2, pw, ph);
                }
                else if (w.MinW > vr.Width + 2 || w.MinH > vr.Height + 2)
                {
                    // o app não encolhe até este espaço: no padrão fixo vira miniatura
                    if (!C.RespectMinSize && !w.NoMini && ShowMini(w, vr, safe)) continue;
                    vr = Fit(RECT.XYWH(vr.Left, vr.Top, Math.Max(vr.Width, w.MinW), Math.Max(vr.Height, w.MinH)), safe);
                }
                EndMini(w);
                Place(w, vr);
            }
        }
        foreach (var f in ws.Floating)
        {
            Show(f);
            EndMini(f);
            if (f.Fs != FsMode.None) Place(f, FsRect(f, null), HWND_TOP);
            else if (f.HasFloatRect) { f.FloatRect = Fit(f.FloatRect, safe); Place(f, f.FloatRect); }
        }
        UpdateBorder();
    }

    RECT FsRect(MWindow w, Tile? t)
    {
        var m = w.Ws!.Mon;
        return w.Fs switch
        {
            FsMode.Fullscreen => m.Bounds,
            FsMode.Maximized => m.Work.Shrink(m.Px(C.GapsOut)),
            _ => t != null ? t.Rect.Shrink(m.Px(C.GapsIn)) : m.Work,
        };
    }

    // ======================================================================= foco
    MWindow? Lookup(IntPtr h)
    {
        if (windows.TryGetValue(h, out var w)) return w;
        var root = GetAncestor(h, GA_ROOTOWNER);
        return root != IntPtr.Zero && windows.TryGetValue(root, out w) ? w : null;
    }

    MWindow? FocusedWindow()
    {
        var w = Lookup(GetForegroundWindow());
        if (w != null) return w;
        var f = activeMon.Current.Focused;
        return f != null && !f.HiddenByUs ? f : null;
    }

    void Focus(MWindow? w, bool warp = true)
    {
        if (w == null) return;
        var ws = w.Ws;
        if (ws != null && !w.Minimized)
        {
            if (w.Tile != null && w.Tile.Current != w) { w.Tile.Active = w.Tile.Members.IndexOf(w); }
            ws.Touch(w);
            if (!ws.IsVisible) { SwitchTo(ws.Mon, ws.Index); return; }
            if (ws.Layout == LayoutKind.Scrolling || w.HiddenByUs) Arrange(ws);
            activeMon = ws.Mon;
        }
        if (!IsWindowVisible(w.Hwnd) && !w.HiddenByUs) ShowWindow(w.Hwnd, SW_SHOWNOACTIVATE);
        ForceForeground(w.Hwnd);
        if (warp && C.WarpCursor)
        {
            var c = (w.Floating || w.Tile == null ? (w.HasFloatRect ? w.FloatRect : VisRect(w.Hwnd)) : w.Tile.Rect).Center;
            SetCursorPos(c.X, c.Y);
        }
        UpdateBorder(w.Hwnd);
    }

    static void ForceForeground(IntPtr h)
    {
        if (GetForegroundWindow() == h) return;
        uint fgT = GetWindowThreadProcessId(GetForegroundWindow(), out _), me = GetCurrentThreadId();
        bool att = fgT != 0 && fgT != me && AttachThreadInput(me, fgT, true);
        if (IsIconic(h)) ShowWindowAsync(h, SW_RESTORE);
        BringWindowToTop(h);
        bool ok = SetForegroundWindow(h);
        if (att) AttachThreadInput(me, fgT, false);
        if (!ok)
        {
            keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(h);
        }
    }

    void OnFocus(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        var w = Lookup(h);
        if (w != null)
        {
            if (w.Ws != null && !w.Minimized)
            {
                var ws = w.Ws;
                if (w.Tile != null && w.Tile.Current != w) { w.Tile.Active = w.Tile.Members.IndexOf(w); Arrange(ws); }
                ws.Touch(w);
                activeMon = ws.Mon;
                if (!ws.IsVisible && C.FocusOnActivate) SwitchTo(ws.Mon, ws.Index);
                else if (ws.Layout == LayoutKind.Scrolling && w.Tile != null && !w.Tile.Visible) Arrange(ws);
            }
            else if (w.Special != null && specialMon != null) activeMon = specialMon;
        }
        else if (!border.Owns(h)) activeMon = MonitorAtCursor();
        UpdateBorder();
    }

    void UpdateBorder(IntPtr? forced = null)
    {
        var fg = forced ?? GetForegroundWindow();
        windows.TryGetValue(fg, out var w);
        if (w == null || Paused || w.HiddenByUs || w.Minimized || w.Fs == FsMode.Fullscreen || C.BorderSize <= 0 || IsIconic(fg))
        {
            border.Hide(); SetActiveDwm(w?.Hwnd ?? IntPtr.Zero);
            return;
        }
        if (fg != borderFor) StartBorderTimer(fg);
        if (borderExpired) { border.Hide(); SetActiveDwm(fg); return; }
        var m = w.Ws?.Mon ?? specialMon ?? activeMon;
        int b = Math.Max(1, m.Px(C.BorderSize));
        var r = w.Mini ? w.MiniRect : VisRect(fg);
        border.Show(r, b, // por dentro da janela: sem espaço entre as janelas, a borda não invade a vizinha
            Config.Color(C.ActiveBorderStart), Config.Color(C.ActiveBorderEnd), fg);
        SetActiveDwm(fg);
    }

    /// <summary>Alternou de janela: mostra a borda e agenda para ela sumir.</summary>
    void StartBorderTimer(IntPtr h)
    {
        borderFor = h; borderExpired = false;
        KillTimer(msgWnd, (UIntPtr)TimerBorder);
        if (C.BorderSeconds > 0) SetTimer(msgWnd, (UIntPtr)TimerBorder, (uint)(C.BorderSeconds * 1000), IntPtr.Zero);
    }

    /// <summary>Atalho de alternar/trocar usado: a borda reaparece mesmo que a janela em foco seja a mesma.</summary>
    void FlashBorder() { borderFor = IntPtr.Zero; UpdateBorder(); }

    void Osd(string text)
    {
        if (!C.ShowOsd) return;
        osd.Show(activeMon, L.T(text), C);
        KillTimer(msgWnd, (UIntPtr)TimerOsd);
        SetTimer(msgWnd, (UIntPtr)TimerOsd, 750, IntPtr.Zero);
    }

    public void OnTimer(int id)
    {
        if (id == TimerOsd) { KillTimer(msgWnd, (UIntPtr)TimerOsd); osd.Hide(); return; }
        if (id == TimerBorder) { KillTimer(msgWnd, (UIntPtr)TimerBorder); borderExpired = true; border.Hide(); return; }
        if (pending.Count > 0 && !Paused)
            foreach (var (h, tries) in pending.ToList())
            {
                if (windows.ContainsKey(h) || !IsWindow(h)) { pending.Remove(h); continue; }
                var w = Manage(h, false);
                if (w != null || tries >= 8) pending.Remove(h); else pending[h] = tries + 1;
            }
        DockReveal();
        if (hiddenDirty) { hiddenDirty = false; SaveHidden(); }
        if (C.FullArea && !Paused && Compat.Tick - taskbarCheck > 1000) { taskbarCheck = Compat.Tick; ShowTaskbar(false); } // o Windows às vezes a mostra de novo
        if (verify.Count > 0 && !Paused && dragW == null && sysMoveW == null && !KeyDown(0x01))
        {
            long now = Compat.Tick;
            foreach (var (ws, at) in verify.ToList())
            {
                if (now < at) continue;
                verify.Remove(ws);
                if (ws.IsVisible && Verify(ws)) Arrange(ws);
            }
        }
    }

    /// <summary>
    /// Confere se cada janela ficou onde foi pedido. Se o app recusou encolher, guarda o tamanho
    /// real como mínimo para o layout dar esse espaço a ela (e tirar das vizinhas).
    /// </summary>
    bool Verify(Workspace ws)
    {
        bool changed = false;
        var safe = Safe(ws.Mon);
        foreach (var t in ws.Tiles)
        {
            var w = t.Current;
            if (w.Mini)
            {
                // a janela real tem de estar guardada fora da tela; se o app se recusar a sair,
                // desiste da miniatura para ele (senão apareceriam as duas)
                GetWindowRect(w.Hwnd, out var pr);
                if (pr.Right <= Monitors.Min(mm => mm.Bounds.Left) + 40) { w.Miss = 0; continue; }
                if (++w.Miss < 3) { ForcePlace(w); verify[ws] = Compat.Tick + 400; continue; }
                w.Miss = 0; w.NoMini = true; changed = true;
                Log.Write("miniatura desligada (app nao saiu da tela): " + w.Process);
                continue;
            }
            if (!t.Visible || w.HiddenByUs || w.Fs != FsMode.None || w.Placed.IsEmpty || IsIconic(w.Hwnd) || !IsWindowVisible(w.Hwnd)) continue;
            var a = VisRect(w.Hwnd);
            int mw = Math.Min(a.Width, safe.Width), mh = Math.Min(a.Height, safe.Height);
            if (a.Same(w.Placed, 2)) { w.Miss = 0; w.Seen = a; continue; }
            // Fora do pedido. Só conclui que o app recusou o tamanho depois de vê-lo parado no mesmo
            // tamanho em 3 conferências seguidas; um app lento ainda está se redimensionando.
            if (!a.Same(w.Seen, 1)) { w.Seen = a; w.Miss = 1; Place(w, w.Placed); verify[ws] = Compat.Tick + 400; continue; }
            // Parada: agora a medida das margens é confiável. Se mudou, só reposiciona.
            int ol = w.Ml, ot = w.Mt, or_ = w.Mr, ob = w.Mb;
            CacheMargins(w);
            if (ol != w.Ml || ot != w.Mt || or_ != w.Mr || ob != w.Mb) { w.Miss = 1; ForcePlace(w); verify[ws] = Compat.Tick + 400; continue; }
            if (++w.Miss < 3) { ForcePlace(w); verify[ws] = Compat.Tick + 400; continue; }
            Log.Write($"nao coube: {w.Process} [{w.Class}] pedido {w.Placed} real {a} margens {w.Ml},{w.Mt},{w.Mr},{w.Mb} min {w.MinW}x{w.MinH} max={IsZoomed(w.Hwnd)}");
            w.Miss = 0;
            if (!C.RespectMinSize)
            {
                if (a.Same(ws.Mon.Bounds, 8))
                {
                    // em tela cheia própria (F11) e não aceitou voltar: não é "tamanho mínimo"
                    Log.Write("tela cheia do app nao voltou ao bloco: " + w.Process);
                    continue;
                }
                // padrão fixo: os espaços não mudam. Guarda o menor tamanho que o app aceitou
                // (visto parado em 3 conferências) e deixa o FixMisfits achar um espaço onde caiba.
                if (a.Width - w.Placed.Width >= 10 && mw > w.MinW) { w.MinW = mw; changed = true; }
                if (a.Height - w.Placed.Height >= 10 && mh > w.MinH) { w.MinH = mh; changed = true; }
                continue;
            }
            int bw = w.MinW, bh = w.MinH;
            QueryMin(w); // o mínimo declarado pelo app é a fonte confiável
            if (w.MinW > bw || w.MinH > bh) { changed = true; continue; }
            // sem mínimo declarado: aceita o tamanho real, no máximo 2 vezes por eixo e só se a
            // diferença for clara (evita "crescer" por erro de poucos pixels na moldura)
            if (a.Width - w.Placed.Width >= 10 && mw > w.MinW && w.LearnW < 2) { w.MinW = mw; w.LearnW++; changed = true; }
            if (a.Height - w.Placed.Height >= 10 && mh > w.MinH && w.LearnH < 2) { w.MinH = mh; w.LearnH++; changed = true; }
        }
        foreach (var f in ws.Floating)
        {
            if (f.HiddenByUs || f.Fs != FsMode.None || IsIconic(f.Hwnd)) continue;
            var a = VisRect(f.Hwnd);
            var fit = Fit(a, safe);
            if (!fit.Same(a, 1)) { f.FloatRect = fit; f.HasFloatRect = true; Place(f, fit); }
        }
        return changed;
    }

    // ======================================================================= workspaces
    void SwitchTo(Monitor mon, int idx)
    {
        if (idx < 0 || idx > 9) return;
        if (idx == mon.Active) { activeMon = mon; return; }
        if (C.HideSpecialOnWorkspaceChange) HideSpecials();
        var old = mon.Current;
        mon.Previous = mon.Active;
        mon.Active = idx;
        Arrange(old);           // esconde
        Arrange(mon.Current);   // mostra
        activeMon = mon;
        var f = mon.Current.Focused ?? mon.Current.Fallback();
        if (f != null) Focus(f);
        else
        {
            border.Hide();
            if (C.WarpCursor) SetCursorPos(mon.Work.Center.X, mon.Work.Center.Y);
        }
        Osd($"{idx + 1}  ·  {Model.Name(mon.Current.Layout)}");
        UpdateTip();
    }

    int NextOccupied(Monitor m, int step)
    {
        for (int k = 1; k < 10; k++)
        {
            int i = ((m.Active + step * k) % 10 + 10) % 10;
            if (!m.Ws[i].IsEmpty) return i;
        }
        return m.Active;
    }

    void MoveToWorkspace(MWindow? w, int idx, bool follow)
    {
        if (w == null || idx < 0 || idx > 9) return;
        var mon = w.Ws?.Mon ?? activeMon;
        var target = mon.Ws[idx];
        if (w.Ws == target) return;
        bool fl = w.Special != null ? true : w.Floating && !w.FloatedByMode;
        var src = Detach(w);
        if (w.Special == null && fl && !w.HasFloatRect) { w.FloatRect = PlaceRect(mon); w.HasFloatRect = true; }
        Attach(w, target, target.Focused?.Tile, fl);
        if (!target.IsVisible) Hide(w);
        if (src != null) Arrange(src);
        Arrange(target);
        if (follow) { target.Touch(w); SwitchTo(mon, idx); Focus(w); }
        else if (src != null && src.Focused != null) Focus(src.Focused, false);
    }

    void SetLayout(Workspace ws, LayoutKind kind)
    {
        if (ws.Layout == kind) return;
        if (ws.Layout == LayoutKind.Floating)
        {
            ws.Layout = kind;
            foreach (var f in ws.Floating.Where(x => x.FloatedByMode).ToList())
            {
                ws.Floating.Remove(f);
                AddTiled(ws, f, null);
            }
        }
        ws.Layout = kind;
        if (kind == LayoutKind.Floating)
        {
            // como workspace-modes.lua: só as janelas lado a lado são "reivindicadas" pelo modo
            foreach (var m in ws.Tiled.Where(x => x.Fs == FsMode.None).ToList())
            {
                RemoveFromTile(m);
                m.Ws = ws; m.Floating = true; m.FloatedByMode = true;
                m.FloatRect = PlaceRect(ws.Mon); m.HasFloatRect = true;
                ws.Floating.Add(m);
            }
        }
        Arrange(ws);
        SaveState();
        Osd($"{ws.Index + 1}  ·  {Model.Name(kind)}");
        UpdateTip();
    }

    void CycleLayout(bool back)
    {
        var order = new[] { LayoutKind.Dwindle, LayoutKind.Scrolling, LayoutKind.Master, LayoutKind.Floating };
        var ws = activeMon.Current;
        int i = Array.IndexOf(order, ws.Layout);
        SetLayout(ws, order[((i + (back ? -1 : 1)) % order.Length + order.Length) % order.Length]);
    }

    void MoveWorkspaceToMonitor(Dir d)
    {
        var mon = activeMon; var tm = MonitorInDir(mon, d);
        if (tm == null) return;
        var a = mon.Current; var b = tm.Current;
        mon.Ws[mon.Active] = b; tm.Ws[tm.Active] = a;
        a.Mon = tm; a.Index = tm.Active; b.Mon = mon; b.Index = mon.Active;
        foreach (var f in a.Floating) f.FloatRect = Translate(f.FloatRect, mon.Work, tm.Work);
        foreach (var f in b.Floating) f.FloatRect = Translate(f.FloatRect, tm.Work, mon.Work);
        foreach (var t in a.Tiles.Concat(b.Tiles)) t.Rect = default;
        foreach (var n in a.Leaves.Values.Concat(b.Leaves.Values)) n.Rect = default;
        Arrange(a); Arrange(b);
        activeMon = tm;
        Focus(a.Focused ?? a.Fallback());
        SaveState();
    }

    void MoveWindowToMonitor(MWindow? w, Dir d)
    {
        if (w?.Ws == null) return;
        var tm = MonitorInDir(w.Ws.Mon, d);
        if (tm == null) return;
        bool fl = w.Floating && !w.FloatedByMode;
        var srcMon = w.Ws.Mon;
        var src = Detach(w);
        if (fl) w.FloatRect = Center(w.FloatRect, tm.Work); // como pop.lua: recentraliza
        var target = tm.Current;
        Attach(w, target, target.Focused?.Tile, fl);
        if (src != null) Arrange(src);
        Arrange(target);
        activeMon = tm;
        Focus(w);
    }

    // ======================================================================= ações de janela
    void ToggleFloat(MWindow? w)
    {
        if (w?.Ws == null || w.Special != null) return;
        var ws = w.Ws;
        if (w.Tile != null)
        {
            RemoveFromTile(w);
            w.Floating = true; w.FloatedByMode = false;
            if (!w.HasFloatRect) { w.FloatRect = PlaceRect(ws.Mon); w.HasFloatRect = true; }
            ws.Floating.Add(w);
            Arrange(ws);
            Place(w, w.FloatRect, HWND_TOP);
        }
        else
        {
            ws.Floating.Remove(w);
            var after = ws.Focused != w ? ws.Focused?.Tile : ws.Tiles.LastOrDefault();
            AddTiled(ws, w, after);
            Arrange(ws);
        }
        Focus(w);
    }

    void TogglePseudo(MWindow? w)
    {
        if (w?.Tile == null) return;
        w.Pseudo = !w.Pseudo;
        if (w.Pseudo)
        {
            var r = w.HasFloatRect ? w.FloatRect : PlaceRect(w.Ws!.Mon);
            w.PseudoW = r.Width; w.PseudoH = r.Height;
        }
        Arrange(w.Ws!);
    }

    void ToggleFs(MWindow? w, FsMode mode)
    {
        if (w?.Ws == null) return;
        foreach (var o in w.Ws.All) if (o != w) o.Fs = FsMode.None;
        w.Fs = w.Fs == mode ? FsMode.None : mode;
        if (w.Fs == FsMode.None && w.Tile != null && w.Ws.Layout == LayoutKind.Floating)
        {
            var ws = w.Ws; RemoveFromTile(w); w.Ws = ws; w.Floating = true; w.FloatedByMode = true;
            if (!w.HasFloatRect) { w.FloatRect = PlaceRect(ws.Mon); w.HasFloatRect = true; }
            ws.Floating.Add(w);
        }
        Arrange(w.Ws);
        Focus(w, false);
    }

    void TogglePop(MWindow? w)
    {
        if (w?.Ws == null) return;
        var ws = w.Ws;
        if (!w.Popped)
        {
            w.PopWasFloat = w.Floating;
            if (w.Tile != null) { RemoveFromTile(w); w.Ws = ws; w.Floating = true; ws.Floating.Add(w); }
            w.Popped = true;
            w.FloatRect = PlaceRect(ws.Mon); w.HasFloatRect = true;
            Arrange(ws);
            Place(w, w.FloatRect, HWND_TOPMOST);
        }
        else
        {
            w.Popped = false;
            SetWindowPos(w.Hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            if (!w.PopWasFloat) { ws.Floating.Remove(w); AddTiled(ws, w, ws.Tiles.LastOrDefault()); }
            Arrange(ws);
        }
        Focus(w);
    }

    void Resize(MWindow? w, int dx, int dy)
    {
        if (w?.Ws == null) return;
        var ws = w.Ws;
        if (w.Tile == null)
        {
            if (!w.HasFloatRect) { w.FloatRect = VisRect(w.Hwnd); w.HasFloatRect = true; }
            var r = w.FloatRect;
            w.FloatRect = Fit(new RECT(r.Left, r.Top, r.Left + Math.Max(100, r.Width + dx), r.Top + Math.Max(80, r.Height + dy)), Safe(ws.Mon));
            Place(w, w.FloatRect);
            UpdateBorder();
            return;
        }
        var area = ws.Mon.Work.Shrink(ws.Mon.Px(C.GapsOut - C.GapsIn));
        if (dx != 0 && !Layouts.ResizeEdge(ws, w.Tile, Dir.Right, dx, area, C)) Layouts.ResizeEdge(ws, w.Tile, Dir.Left, -dx, area, C);
        if (dy != 0 && !Layouts.ResizeEdge(ws, w.Tile, Dir.Down, dy, area, C)) Layouts.ResizeEdge(ws, w.Tile, Dir.Up, -dy, area, C);
        Arrange(ws);
    }

    void FocusDir(Dir d)
    {
        var mon = activeMon; var ws = mon.Current;
        var w = FocusedWindow();
        if (w != null && w.Ws == ws)
        {
            MWindow? target = null;
            if (w.Tile != null)
            {
                var n = Layouts.Neighbor(ws, w.Tile, d);
                target = n?.Current;
                if (target == null && ws.Layout != LayoutKind.Scrolling)
                    target = Layouts.Geo(w.Tile.Rect, ws.Floating.Select(f => (f, VisRect(f.Hwnd))), d);
            }
            else
            {
                var cands = ws.Tiles.Where(t => t.Visible).Select(t => (t.Current, t.Rect))
                    .Concat(ws.Floating.Where(f => f != w).Select(f => (f, VisRect(f.Hwnd))));
                target = Layouts.Geo(VisRect(w.Hwnd), cands, d);
            }
            if (target != null) { Focus(target); return; }
        }
        else if (ws.Focused != null && !ws.Focused.HiddenByUs) { Focus(ws.Focused); return; }

        var tm = MonitorInDir(mon, d);
        if (tm == null) return;
        var tw = tm.Current.Focused ?? tm.Current.Fallback();
        activeMon = tm;
        if (tw != null) Focus(tw);
        else { border.Hide(); SetCursorPos(tm.Work.Center.X, tm.Work.Center.Y); }
    }

    /// <summary>
    /// Alternar: se o foco está numa janela pequena, ela troca de lugar com a maior. Se o foco já
    /// está na maior, ela troca com a pequena seguinte. Só duas janelas mudam por vez e os espaços
    /// do layout continuam iguais.
    /// </summary>
    void Promote(MWindow? w, bool back)
    {
        var ws = activeMon.Current;
        if (ws.Layout == LayoutKind.Floating || ws.Tiles.Count < 2) return;
        Tile big = ws.Tiles[0]; long best = -1;
        foreach (var t in ws.Tiles)
        {
            long area = (long)t.Rect.Width * t.Rect.Height;
            if (area > best) { best = area; big = t; }
        }
        var cur = w != null && w.Ws == ws ? w.Tile : null;
        if (cur != null && cur != big)
        {
            Layouts.Swap(ws, cur, big);
            Arrange(ws);
            Focus(cur.Current);
            return;
        }
        // Foco já na grande: só duas janelas trocam por vez. A cada toque entra a pequena seguinte.
        var small = ws.Tiles.Where(t => t != big).ToList();
        int n = small.Count;
        ws.PromoteNext = ((ws.PromoteNext + (back ? -1 : 0)) % n + n) % n;
        var next = small[ws.PromoteNext];
        if (!back) ws.PromoteNext = (ws.PromoteNext + 1) % n;
        Layouts.Swap(ws, big, next);
        Arrange(ws);
        Focus(next.Current);
    }

    void SwapDir(MWindow? w, Dir d)
    {
        if (w?.Ws == null || w.Tile == null) return;
        var ws = w.Ws;
        var n = Layouts.Neighbor(ws, w.Tile, d);
        if (n == null) { MoveWindowToMonitor(w, d); return; }
        Layouts.Swap(ws, w.Tile, n);
        Arrange(ws);
        Focus(w);
    }

    void FocusMonitor(int step)
    {
        int i = Monitors.IndexOf(activeMon);
        var m = Monitors[((i + step) % Monitors.Count + Monitors.Count) % Monitors.Count];
        activeMon = m;
        var f = m.Current.Focused ?? m.Current.Fallback();
        if (f != null) Focus(f); else SetCursorPos(m.Work.Center.X, m.Work.Center.Y);
    }

    // ======================================================================= grupos (abas)
    void GroupToggle(MWindow? w)
    {
        if (w?.Tile == null) return;
        var t = w.Tile; var ws = w.Ws!;
        if (t.IsGroup)
        {
            foreach (var m in t.Members.Where(x => x != t.Current).ToList())
            {
                RemoveFromTile(m);
                AddTiled(ws, m, t);
            }
            t.IsGroup = false;
            if (bars.Remove(t, out var b)) b.Destroy();
        }
        else t.IsGroup = true;
        Arrange(ws);
    }

    void GroupOut(MWindow? w)
    {
        if (w?.Tile == null || !w.Tile.IsGroup) return;
        var t = w.Tile; var ws = w.Ws!;
        if (t.Members.Count == 1) { t.IsGroup = false; if (bars.Remove(t, out var b)) b.Destroy(); }
        else { RemoveFromTile(w); AddTiled(ws, w, t); }
        Arrange(ws);
        Focus(w);
    }

    void MoveIntoGroup(MWindow? w, Dir d)
    {
        if (w?.Tile == null) return;
        var ws = w.Ws!;
        var target = Layouts.Neighbor(ws, w.Tile, d);
        if (target == null || !target.IsGroup) return;
        RemoveFromTile(w);
        w.Ws = ws;
        target.Members.Add(w); w.Tile = target; target.Active = target.Members.Count - 1;
        Arrange(ws);
        Focus(w);
    }

    void GroupStep(MWindow? w, int step, int? index = null)
    {
        var t = w?.Tile;
        if (t == null || !t.IsGroup || t.Members.Count == 0) return;
        int n = t.Members.Count;
        int i = index ?? ((t.Active + step) % n + n) % n;
        if (i < 0 || i >= n) return;
        GroupActivate(t, i);
    }

    void GroupActivate(Tile t, int i)
    {
        if (i < 0 || i >= t.Members.Count) return;
        t.Active = i;
        var ws = t.Current.Ws;
        if (ws == null) return;
        Arrange(ws);
        Focus(t.Current, false);
    }

    // ======================================================================= scratchpad / console Quake
    void HideSpecials()
    {
        if (scratchShown) { foreach (var x in scratch) Hide(x); scratchShown = false; }
        if (qconShown) { foreach (var x in qcon) Hide(x); qconShown = false; }
    }

    void ToggleSpecial(List<MWindow> list)
    {
        bool isQ = list == qcon;
        bool shown = isQ ? qconShown : scratchShown;
        if (shown)
        {
            foreach (var x in list) Hide(x);
            if (isQ) qconShown = false; else scratchShown = false;
            Focus(activeMon.Current.Focused, false);
            return;
        }
        if (isQ && list.Count == 0)
        {
            qconPendingUntil = DateTime.Now.AddSeconds(6);
            Exec(C.QconsoleCommand);
            return;
        }
        if (isQ) qconShown = true; else scratchShown = true;
        specialMon = activeMon;
        ShowSpecial(list);
    }

    void ShowSpecial(List<MWindow> list)
    {
        var m = specialMon ?? activeMon;
        foreach (var x in list)
        {
            Show(x);
            if (list == qcon) x.FloatRect = QconRect(m);
            else if (!x.HasFloatRect || !m.Work.Contains(x.FloatRect.Center)) x.FloatRect = PlaceRect(m);
            x.FloatRect = Fit(x.FloatRect, Safe(m));
            x.HasFloatRect = true;
            Place(x, x.FloatRect, HWND_TOPMOST);
        }
        if (list.Count > 0) Focus(list[list.Count - 1], false);
    }

    void MoveToSpecial(MWindow? w, List<MWindow> list)
    {
        if (w == null || w.Special == list) return;
        var src = Detach(w);
        w.Special = list; w.Floating = true; list.Add(w);
        if (!w.HasFloatRect) { w.FloatRect = PlaceRect(src?.Mon ?? activeMon); w.HasFloatRect = true; }
        bool shown = list == qcon ? qconShown : scratchShown;
        if (shown) ShowSpecial(list); else Hide(w);
        if (src != null) { Arrange(src); Focus(src.Focused, false); }
        UpdateBorder();
    }

    // ======================================================================= arrastar
    public bool DragBegin(POINT p, bool resize)
    {
        var w = Lookup(GetAncestor(WindowFromPoint(p), GA_ROOT));
        if (w == null || w.Fs != FsMode.None || w.Minimized) return false;
        dragW = w; dragResize = resize; dragStart = p;
        dragRect = dragCur = VisRect(w.Hwnd);
        ForceForeground(w.Hwnd);
        SetWindowPos(w.Hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
        return true;
    }

    public void DragMove(POINT p)
    {
        if (dragW == null) return;
        int dx = p.X - dragStart.X, dy = p.Y - dragStart.Y;
        var r = dragRect;
        dragCur = dragResize
            ? new RECT(r.Left, r.Top, r.Left + Math.Max(100, r.Width + dx), r.Top + Math.Max(80, r.Height + dy))
            : r.Offset(dx, dy);
        Place(dragW, dragCur);
        UpdateBorder(dragW.Hwnd);
    }

    public void DragEnd(POINT p)
    {
        var w = dragW; dragW = null;
        if (w?.Ws == null) { if (w != null && w.Special != null) { w.FloatRect = Fit(dragCur, Safe(specialMon ?? activeMon)); w.HasFloatRect = true; Place(w, w.FloatRect); } return; }
        if (w.Tile == null) FloatMoved(w, dragCur);
        else if (dragResize) TiledResized(w, dragRect, dragCur);
        else TiledDropped(w, p);
    }

    void OnMoveSizeStart(MWindow w) { sysMoveW = w; sysMoveRect = VisRect(w.Hwnd); }

    void OnMoveSizeEnd(MWindow w)
    {
        if (sysMoveW != w) return;
        sysMoveW = null;
        var now = VisRect(w.Hwnd);
        if (w.Special != null) { w.FloatRect = Fit(now, Safe(specialMon ?? activeMon)); w.HasFloatRect = true; Place(w, w.FloatRect); return; }
        if (w.Ws == null) return;
        if (w.Tile == null) { FloatMoved(w, now); return; }
        if (Math.Abs(now.Width - sysMoveRect.Width) <= 4 && Math.Abs(now.Height - sysMoveRect.Height) <= 4)
        {
            GetCursorPos(out var p);
            TiledDropped(w, p);
        }
        else TiledResized(w, sysMoveRect, now); // resize_on_border
    }

    void FloatMoved(MWindow w, RECT r)
    {
        w.FloatRect = r; w.HasFloatRect = true;
        var mon = MonitorAt(r.Center);
        if (w.Ws != null && mon != w.Ws.Mon)
        {
            bool byMode = w.FloatedByMode;
            var src = Detach(w);
            Attach(w, mon.Current, null, !byMode);
            if (src != null) Arrange(src);
            Arrange(mon.Current);
            activeMon = mon;
        }
        w.FloatRect = Fit(w.FloatRect, Safe(mon));
        Place(w, w.FloatRect);
        UpdateBorder();
    }

    void TiledDropped(MWindow w, POINT p)
    {
        var ws = w.Ws!;
        var mon = MonitorAt(p);
        var tws = mon.Current;
        var hit = tws.Tiles.FirstOrDefault(t => t.Visible && t.Rect.Contains(p) && t != w.Tile);
        // Onde soltou dentro do bloco de destino: no meio troca as duas de lugar;
        // perto de uma borda encaixa a janela daquele lado e as outras se reajustam.
        Dir? side = null;
        if (hit != null && !hit.Rect.IsEmpty)
        {
            double fx = (p.X - hit.Rect.Left) / (double)hit.Rect.Width, fy = (p.Y - hit.Rect.Top) / (double)hit.Rect.Height;
            if (fx < 0.3 || fx > 0.7 || fy < 0.3 || fy > 0.7)
            {
                double best = Math.Min(Math.Min(fx, 1 - fx), Math.Min(fy, 1 - fy));
                side = best == fx ? Dir.Left : best == 1 - fx ? Dir.Right : best == fy ? Dir.Up : Dir.Down;
            }
        }
        if (tws == ws)
        {
            var mine = w.Tile!;
            if (hit != null && side != null) { Layouts.Remove(ws, mine); Layouts.InsertSide(ws, mine, hit, side.Value); }
            else if (hit != null) Layouts.Swap(ws, mine, hit);
            Arrange(ws);
        }
        else
        {
            Detach(w);
            Attach(w, tws, hit, false);
            if (hit != null && side != null && w.Tile != null) { Layouts.Remove(tws, w.Tile); Layouts.InsertSide(tws, w.Tile, hit, side.Value); }
            Arrange(ws); Arrange(tws);
            activeMon = mon;
        }
        Focus(w, false);
    }

    void TiledResized(MWindow w, RECT before, RECT after)
    {
        var ws = w.Ws!; var t = w.Tile!;
        var area = ws.Mon.Work.Shrink(ws.Mon.Px(C.GapsOut - C.GapsIn));
        Layouts.ResizeEdge(ws, t, Dir.Left, after.Left - before.Left, area, C);
        Layouts.ResizeEdge(ws, t, Dir.Right, after.Right - before.Right, area, C);
        Layouts.ResizeEdge(ws, t, Dir.Up, after.Top - before.Top, area, C);
        Layouts.ResizeEdge(ws, t, Dir.Down, after.Bottom - before.Bottom, area, C);
        Arrange(ws);
    }

    // ======================================================================= eventos do sistema
    public void OnWinEvent(uint ev, IntPtr h, int idObject, int idChild)
    {
        if (idObject != 0 || idChild != 0 || h == IntPtr.Zero) return;
        windows.TryGetValue(h, out var w);
        if (Paused)
        {
            if (ev == EVENT_OBJECT_DESTROY && w != null) { Detach(w); windows.Remove(h); }
            return;
        }
        bool ours = w != null && Compat.Tick - w.LastOpTick < 1000;
        switch (ev)
        {
            case EVENT_OBJECT_SHOW:
            case EVENT_OBJECT_UNCLOAKED:
                if (w == null) { pending.TryAdd(h, 0); break; }
                if (w.HiddenByUs && !ours)
                {
                    // um app ativou uma janela que estava escondida (focus_on_activate)
                    w.HiddenByUs = false;
                    if (w.Special != null) { var l = w.Special; if (l == qcon) qconShown = true; else scratchShown = true; specialMon = activeMon; ShowSpecial(l); }
                    else if (w.Ws != null && C.FocusOnActivate) { w.Ws.Touch(w); if (!w.Ws.IsVisible) SwitchTo(w.Ws.Mon, w.Ws.Index); else Arrange(w.Ws); }
                }
                break;

            case EVENT_OBJECT_HIDE:
            case EVENT_OBJECT_CLOAKED:
                if (w != null && !w.HiddenByUs && !ours && !w.Minimized) Unmanage(w, false);
                pending.Remove(h);
                break;

            case EVENT_OBJECT_DESTROY:
                if (w != null) Unmanage(w, true);
                pending.Remove(h);
                break;

            case EVENT_SYSTEM_FOREGROUND:
                OnFocus(h);
                break;

            case EVENT_SYSTEM_MINIMIZESTART:
                if (w?.Ws != null && !w.Minimized)
                {
                    var ws = w.Ws; bool wasF = w.Floating && !w.FloatedByMode;
                    Detach(w);
                    w.Minimized = true; w.WasFloat = wasF; w.Ws = ws; ws.Minimized.Add(w);
                    Arrange(ws);
                }
                break;

            case EVENT_SYSTEM_MINIMIZEEND:
                if (w != null && w.Minimized)
                {
                    var old = w.Ws; bool wasF = w.WasFloat;
                    Detach(w);
                    var target = activeMon.Current;
                    Attach(w, target, target.Focused?.Tile, wasF);
                    if (old != null && old != target) Arrange(old);
                    Arrange(target);
                    target.Touch(w);
                }
                break;

            case EVENT_SYSTEM_MOVESIZESTART:
                if (w != null) OnMoveSizeStart(w);
                break;

            case EVENT_SYSTEM_MOVESIZEEND:
                if (w != null) OnMoveSizeEnd(w);
                break;

            case EVENT_OBJECT_LOCATIONCHANGE:
                if (w == null) break;
                if (w.Tile != null && sysMoveW != w && dragW != w && IsZoomed(h) && w.Fs == FsMode.None)
                {
                    // suppress_event = maximize (windows.lua): janela lado a lado não maximiza
                    ShowWindowAsync(h, SW_RESTORE);
                    if (w.Ws != null) Arrange(w.Ws);
                }
                else
                {
                    if (h == GetForegroundWindow()) UpdateBorder(h);
                    // A janela saiu do lugar por conta própria (ex.: F11 no Explorador ou no navegador
                    // estica a janela para a tela inteira): confere logo e devolve ao espaço dela.
                    // O app continua no modo tela cheia dele, só que do tamanho do bloco.
                    if (w.Tile != null && w.Ws != null && w.Ws.IsVisible && !w.Mini && !w.HiddenByUs && w.Fs == FsMode.None
                        && sysMoveW != w && dragW != w && !w.Placed.IsEmpty && !verify.ContainsKey(w.Ws)
                        && !VisRect(h).Same(w.Placed, 3))
                        verify[w.Ws] = Compat.Tick + 150;
                }
                break;

            case EVENT_OBJECT_NAMECHANGE:
                if (w?.Tile != null && w.Tile.IsGroup && w.Ws != null && w.Ws.IsVisible) Arrange(w.Ws);
                break;
        }
    }

    // ======================================================================= comandos
    public void Execute(BindingCfg b)
    {
        try { Run(b); }
        catch (Exception e) { Log.Write($"erro em {b.Action}: {e}"); }
    }

    void Run(BindingCfg b)
    {
        var w = FocusedWindow();
        int n = int.TryParse(b.Arg, out var v) ? v : 0;
        var d = Model.ParseDir(b.Arg);
        switch (b.Action)
        {
            case "close": w = Lookup(GetForegroundWindow()); if (w != null) PostMessageW(w.Hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero); break;
            case "close_all": foreach (var x in windows.Values.ToList()) PostMessageW(x.Hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero); break;
            case "exec": Exec(b.Arg); break;
            case "toggle_split": if (w?.Tile != null) { Layouts.ToggleSplit(w.Ws!, w.Tile); Arrange(w.Ws!); } break;
            case "pseudo": TogglePseudo(w); break;
            case "toggle_float": ToggleFloat(w); break;
            case "fullscreen": ToggleFs(w, FsMode.Fullscreen); break;
            case "toggle_full_area": ToggleFullArea(); break;
            case "tiled_fullscreen": ToggleFs(w, FsMode.TiledFullscreen); break;
            case "maximize": ToggleFs(w, FsMode.Maximized); break;
            case "pop": TogglePop(w); break;
            case "save_width": if (w != null) { savedWidth = VisRect(w.Hwnd).Width; Osd("Largura salva"); } break;
            case "restore_width": if (w != null && savedWidth > 0) Resize(w, savedWidth - VisRect(w.Hwnd).Width, 0); break;
            case "cycle_layout": CycleLayout(b.Arg == "back"); break;
            case "layout": { var k = Model.ParseLayout(b.Arg); if (k != null) SetLayout(activeMon.Current, k.Value); break; }
            case "promote": Promote(w, b.Arg == "back"); FlashBorder(); break;
            case "focus": if (d != null) FocusDir(d.Value); FlashBorder(); break;
            case "workspace": SwitchTo(activeMon, n - 1); break;
            case "move_to_workspace": MoveToWorkspace(w, n - 1, true); break;
            case "move_to_workspace_silent": MoveToWorkspace(w, n - 1, false); break;
            case "workspace_next": SwitchTo(activeMon, NextOccupied(activeMon, 1)); break;
            case "workspace_prev": SwitchTo(activeMon, NextOccupied(activeMon, -1)); break;
            case "workspace_former": SwitchTo(activeMon, activeMon.Previous); break;
            case "scratchpad": ToggleSpecial(scratch); break;
            case "move_to_scratchpad": MoveToSpecial(w, scratch); break;
            case "qconsole": ToggleSpecial(qcon); break;
            case "move_to_qconsole": MoveToSpecial(w, qcon); break;
            case "minimize": if (w != null) ShowWindowAsync(w.Hwnd, SW_MINIMIZE); break;
            case "move_workspace_to_monitor": if (d != null) MoveWorkspaceToMonitor(d.Value); break;
            case "move_window_to_monitor": if (d != null) MoveWindowToMonitor(w, d.Value); break;
            case "swap": if (d != null) SwapDir(w, d.Value); FlashBorder(); break;
            case "resize":
                {
                    var p = (b.Arg ?? "0,0").Split(',');
                    if (p.Length == 2 && int.TryParse(p[0], out int dx) && int.TryParse(p[1], out int dy))
                    {
                        var m = w?.Ws?.Mon ?? activeMon;
                        Resize(w, m.Px(dx), m.Px(dy));
                    }
                    break;
                }
            case "group_toggle": GroupToggle(w); break;
            case "group_out": GroupOut(w); break;
            case "move_into_group": if (d != null) MoveIntoGroup(w, d.Value); break;
            case "group_next": GroupStep(w, 1); break;
            case "group_prev": GroupStep(w, -1); break;
            case "group_index": GroupStep(w, 0, n - 1); break;
            case "focus_monitor": FocusMonitor(b.Arg != null && b.Arg.StartsWith("-") ? -1 : 1); break;
            case "monitor_scaling": Exec("ms-settings:display"); break;
            case "reload": Reload(); break;
            case "pause": TogglePause(); break;
            default: Log.Write("ação desconhecida: " + b.Action); break;
        }
    }

    public void SetActiveLayout(LayoutKind k) => SetLayout(activeMon.Current, k);
    public LayoutKind ActiveLayout => activeMon.Current.Layout;

    public static void Exec(string? cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return;
        cmd = cmd.Trim();
        string file = cmd, args = "";
        if (cmd.StartsWith("\"")) { int e = cmd.IndexOf('"', 1); if (e > 0) { file = cmd.Substring(1, e - 1); args = cmd.Substring(e + 1).Trim(); } }
        else { int s = cmd.IndexOf(' '); if (s > 0) { file = cmd.Substring(0, s); args = cmd.Substring(s + 1); } }
        ShellExecuteW(IntPtr.Zero, "open", file, args.Length > 0 ? args : null, null, SW_SHOWNORMAL);
    }

    public void Announce(string text) => Osd(text);

    public void UpdateTip() => TipChanged?.Invoke($"MiniWin {Program.Version} — workspace {activeMon.Active + 1} · {Model.Name(activeMon.Current.Layout)}{(Paused ? " (" + L.T("pausado") + ")" : "")}");
    public event Action<string>? TipChanged;

    // ======================================================================= persistência
    void SaveHidden()
    {
        try
        {
            var list = windows.Values.Where(w => w.HiddenByUs || w.Mini).Select(w => w.Hwnd.ToInt64()).Concat(dockHidden.Select(h => h.ToInt64())).ToList();
            File.WriteAllText(HiddenFile, Json.Write(list));
        }
        catch { }
    }

    /// <summary>Se o MiniWin caiu antes, mostra de novo as janelas que ele tinha escondido.</summary>
    static void RecoverHidden()
    {
        try
        {
            if (!File.Exists(HiddenFile)) return;
            var list = Json.Read<List<long>>(File.ReadAllText(HiddenFile)) ?? new();
            foreach (var v in list)
            {
                var h = new IntPtr(v);
                if (!IsWindow(h)) continue;
                if (!IsWindowVisible(h)) ShowWindowAsync(h, SW_SHOWNA);
                // janela que estava guardada fora da tela (miniatura): volta para a tela
                GetWindowRect(h, out var r);
                if (r.Right <= GetSystemMetrics(76) + 40) SetWindowPos(h, IntPtr.Zero, 80, 80, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
            File.Delete(HiddenFile);
        }
        catch { }
    }

    void SaveState()
    {
        try
        {
            var s = Monitors.ToDictionary(m => m.Device, m => m.Ws.Select(w => Model.Name(w.Layout)).ToArray());
            File.WriteAllText(StateFile, Json.Write(s));
        }
        catch { }
    }

    void LoadState()
    {
        try
        {
            if (!File.Exists(StateFile)) return;
            var s = Json.Read<Dictionary<string, string[]>>(File.ReadAllText(StateFile));
            if (s == null) return;
            foreach (var m in Monitors)
                if (s.TryGetValue(m.Device, out var arr))
                    for (int i = 0; i < Math.Min(10, arr.Length); i++)
                        m.Ws[i].Layout = Model.ParseLayout(arr[i]) ?? m.Ws[i].Layout;
        }
        catch { }
    }
}
