using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Botão "Atalhos" sempre visível (por padrão no canto superior esquerdo). Clicar abre a lista
/// de atalhos logo abaixo; arrastar muda o botão de lugar, e a posição fica salva.
/// </summary>
public sealed class ShortcutMenu
{
    sealed class Button : Layered
    {
        readonly ShortcutMenu o;
        bool down, dragged; POINT start, origin;
        public Button(ShortcutMenu o) : base(false, true) { this.o = o; }

        protected override void OnMouse(uint msg)
        {
            GetCursorPos(out var p);
            if (msg == WM_LBUTTONDOWN)
            {
                down = true; dragged = false; start = p; origin = o.pos;
                SetCapture(Hwnd);
            }
            else if (msg == WM_MOUSEMOVE && down)
            {
                int dx = p.X - start.X, dy = p.Y - start.Y;
                if (!dragged && Math.Abs(dx) + Math.Abs(dy) < 5) return;
                if (!dragged) { dragged = true; o.ClosePanel(); }
                o.MoveTo(new POINT(origin.X + dx, origin.Y + dy));
            }
            else if (msg == WM_RBUTTONUP) { o.ClosePanel(); o.RightClick?.Invoke(); }
            else if (msg == WM_LBUTTONUP && down)
            {
                down = false;
                ReleaseCapture();
                if (dragged) o.SavePos(); else o.Toggle();
            }
        }

        public unsafe void Draw(RECT r, double s, Config c, bool open)
        {
            var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
            int b = Math.Max(1, (int)Math.Round(c.BorderSize * s / 2 + 0.5));
            Present(r, HWND_TOPMOST, (dc, px, w, h) =>
            {
                Compose(px, w, 0, w, 0, h, ((byte)0x12, (byte)0x12, (byte)0x12, (byte)0xEE), 1.0);
                uint white = Premul(255, 255, 255, 1);
                // ícone de menu (três traços)
                int lw = (int)(14 * s), lx = (w - lw) / 2, lt = Math.Max(2, (int)(1.5 * s)), gap = (int)(5 * s);
                for (int i = -1; i <= 1; i++)
                    for (int y = h / 2 + i * gap - lt / 2, n = 0; n < lt; n++, y++)
                        for (int x = lx; x < lx + lw; x++) if (y >= 0 && y < h) px[y * w + x] = white;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (x < b || y < b || x >= w - b || y >= h - b) px[y * w + x] = Grad(c1, c2, (x / (double)w + y / (double)h) / 2);
            });
        }
    }

    sealed class Panel : Layered
    {
        readonly ShortcutMenu o;
        public Panel(ShortcutMenu o) : base(false, true) { this.o = o; }

        public unsafe void Draw(RECT r, double s, Config c, List<(string keys, string desc)> rows, int cols, int perCol)
        {
            var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
            int b = Math.Max(1, (int)Math.Round(c.BorderSize * s));
            int pad = (int)(PadL * s), rowH = (int)(RowL * s), keyW = (int)(KeyL * s), colW = (int)(ColL * s), head = (int)(HeadL * s);
            var bg = ((byte)0x12, (byte)0x12, (byte)0x12, (byte)0xF2);
            Present(r, HWND_TOPMOST, (dc, px, w, h) =>
            {
                SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
                SelectObject(dc, Font((int)(14 * s), 700, "Segoe UI"));
                var tr = new RECT(pad, pad / 2, w - pad, head);
                DrawTextW(dc, L.T("Atalhos") + "   ·   " + L.T("Win = tecla Windows") + "   ·   v" + Program.Version, -1, ref tr, 0x4 | 0x20 | 0x8000);
                for (int i = 0; i < rows.Count; i++)
                {
                    int col = i / perCol, row = i % perCol, x0 = pad + col * colW, y0 = head + row * rowH;
                    SelectObject(dc, Font((int)(12 * s), 700, "Segoe UI"));
                    var kr = new RECT(x0, y0, x0 + keyW - (int)(8 * s), y0 + rowH);
                    DrawTextW(dc, rows[i].keys, -1, ref kr, 0x4 | 0x20 | 0x8000);
                    SelectObject(dc, Font((int)(12 * s), 400, "Segoe UI"));
                    var dr = new RECT(x0 + keyW, y0, x0 + colW - (int)(10 * s), y0 + rowH);
                    DrawTextW(dc, rows[i].desc, -1, ref dr, 0x4 | 0x20 | 0x8000);
                }
                GdiFlush();
                // título e descrições em branco; teclas na cor da borda ativa
                Compose(px, w, 0, w, 0, head, bg, 1.0);
                Compose(px, w, 0, w, head, h, bg, 0.92);
                for (int col = 0; col < cols; col++)
                {
                    int x0 = pad + col * colW;
                    Tint(px, w, x0, Math.Min(w, x0 + keyW - (int)(8 * s)), head, h, bg, c1.r, c1.g, c1.b);
                }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (x < b || y < b || x >= w - b || y >= h - b) px[y * w + x] = Grad(c1, c2, (x / (double)w + y / (double)h) / 2);
            });
        }
    }

    const int PadL = 14, RowL = 24, KeyL = 150, ColL = 400, HeadL = 34, BtnW = 30, BtnH = 28;
    static string PosFile => Path.Combine(Config.Dir, "menu.json");

    Config c;
    readonly Button btn;
    readonly Panel panel;
    POINT pos; bool hasPos, open;
    RECT btnRect, panelRect;
    public bool IsOpen => open;
    /// <summary>Botão direito no botão: abre o menu do MiniWin (o mesmo do ícone da bandeja).</summary>
    public Action? RightClick;
    List<(string keys, string desc)> rows = new();

    public ShortcutMenu(Config c)
    {
        this.c = c;
        btn = new Button(this);
        panel = new Panel(this);
        try
        {
            if (File.Exists(PosFile))
            {
                var d = Json.Read<Dictionary<string, int>>(File.ReadAllText(PosFile));
                if (d != null && d.TryGetValue("V", out int v) && v == 3 && d.TryGetValue("X", out int x) && d.TryGetValue("Y", out int y)) { pos = new POINT(x, y); hasPos = true; }
            }
        }
        catch { }
        Update(c);
    }

    public void Update(Config cfg)
    {
        c = cfg;
        rows = BuildRows(c.Bindings);
        ClosePanel();
        Show();
    }

    public void Destroy() { btn.Destroy(); panel.Destroy(); }

    (RECT work, double scale) MonitorAt(POINT p)
    {
        var h = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        GetMonitorInfoW(h, ref mi);
        double s = GetDpiForMonitor(h, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1.0;
        return (mi.rcMonitor, s); // a tela inteira: o botão pode ficar no canto (0,0), por cima da barra de tarefas
    }

    RECT BtnRect(out double s, out RECT work)
    {
        if (!hasPos)
        {
            // padrão: canto extremo superior esquerdo do monitor principal
            var (w0, s0) = MonitorAt(new POINT(0, 0));
            pos = new POINT(w0.Left, w0.Top); hasPos = true; // encostado no canto, sem margem
        }
        (work, s) = MonitorAt(pos);
        int w = (int)(BtnW * s), h = (int)(BtnH * s);
        pos = new POINT(Compat.Clamp(pos.X, work.Left, Math.Max(work.Left, work.Right - w)), Compat.Clamp(pos.Y, work.Top, Math.Max(work.Top, work.Bottom - h)));
        return RECT.XYWH(pos.X, pos.Y, w, h);
    }

    /// <summary>Mostra (ou redesenha) o botão; também o traz de volta para dentro da tela.</summary>
    public void Show()
    {
        if (!c.ShowShortcutMenu) { btn.Hide(); panel.Hide(); open = false; return; }
        var r = BtnRect(out double s, out _);
        btnRect = r;
        btn.Draw(r, s, c, open);
    }

    /// <summary>Mantém o botão por cima de tudo, inclusive da barra de tarefas.</summary>
    public void Raise()
    {
        if (c.ShowShortcutMenu && btn.Visible) SetWindowPos(btn.Hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    void MoveTo(POINT p) { pos = p; Show(); }

    void SavePos()
    {
        try { File.WriteAllText(PosFile, Json.Write(new Dictionary<string, int> { ["V"] = 3, ["X"] = pos.X, ["Y"] = pos.Y })); } catch { }
    }

    void Toggle() { if (open) ClosePanel(); else OpenPanel(); }

    public void ClosePanel()
    {
        if (!open) return;
        open = false; Input.WatchClicks = false;
        panel.Hide();
        Show();
    }

    /// <summary>Clique em qualquer lugar fora do botão e da lista fecha a lista.</summary>
    public void ClickAt(POINT p) { if (open && !btnRect.Contains(p) && !panelRect.Contains(p)) ClosePanel(); }

    void OpenPanel()
    {
        var br = BtnRect(out double s, out var work);
        int pad = (int)(PadL * s), rowH = (int)(RowL * s), colW = (int)(ColL * s), head = (int)(HeadL * s);
        // usa quantas colunas forem precisas para a lista caber na altura do monitor
        int maxRows = Math.Max(5, (work.Height - head - pad - (int)(BtnH * s) - 16) / rowH);
        int cols = Math.Max(1, (rows.Count + maxRows - 1) / maxRows);
        while (cols > 1 && pad * 2 + cols * colW > work.Width) cols--;
        int perCol = Math.Min(maxRows, (rows.Count + cols - 1) / cols);
        var shown = rows.Take(perCol * cols).ToList();
        int w = pad * 2 + cols * colW, h = head + perCol * rowH + pad;
        int gap = (int)(4 * s);
        int x = Compat.Clamp(br.Left, work.Left, Math.Max(work.Left, work.Right - w));
        int y = br.Bottom + gap;
        if (y + h > work.Bottom) y = br.Top - gap - h >= work.Top ? br.Top - gap - h : Math.Max(work.Top, work.Bottom - h);
        open = true; Input.WatchClicks = true;
        panelRect = RECT.XYWH(x, y, w, Math.Min(h, work.Height));
        panel.Draw(panelRect, s, c, shown, cols, perCol);
        Show();
    }

    // ---------- lista resumida
    static string Short(string key) => key.ToUpperInvariant() switch
    {
        "LEFT" => "←", "RIGHT" => "→", "UP" => "↑", "DOWN" => "↓",
        "RETURN" or "ENTER" => "Enter", "GRAVE" => "'", "MINUS" => "−", "EQUAL" => "=", "SLASH" => "/",
        "WHEEL_DOWN" => L.T("Roda") + "↓", "WHEEL_UP" => L.T("Roda") + "↑", "TAB" => "Tab", "HOME" => "Home", "SPACE" => L.T("Espaço"),
        var k => k,
    };

    static (string mods, string key) Split(string keys)
    {
        var parts = keys.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).ToList();
        if (parts.Count == 0) return ("", "");
        string key = parts[parts.Count - 1];
        var mods = parts.Take(parts.Count - 1).Select(m => m.ToUpperInvariant() switch
        {
            "SUPER" or "WIN" or "META" => "Win", "SHIFT" => "Shift", "CTRL" or "CONTROL" => "Ctrl", "ALT" => "Alt", var o => o,
        });
        return (string.Join(" + ", mods), key);
    }

    /// <summary>Só os atalhos marcados com "Menu"; teclas da mesma ação (W A S D, 1…5) viram uma linha.</summary>
    static List<(string, string)> BuildRows(List<BindingCfg> bindings)
    {
        var groups = new List<(string id, string mods, string label, List<string> keys)>();
        foreach (var b in bindings)
        {
            if (string.IsNullOrWhiteSpace(b.Menu)) continue;
            var (mods, key) = Split(b.Keys);
            string id = mods + "|" + b.Menu;
            var g = groups.FirstOrDefault(x => x.id == id);
            if (g.keys == null) groups.Add((id, mods, b.Menu!, new List<string> { key })); else g.keys.Add(key);
        }
        var res = new List<(string, string)>();
        foreach (var (id, mods, label, keys) in groups)
        {
            string k;
            if (keys.Count == 1) k = Short(keys[0]);
            else if (keys.All(x => x.Length == 1 && char.IsDigit(x[0]))) k = keys[0] + "…" + keys[keys.Count - 1];
            else if (keys.All(x => x.ToUpperInvariant() is "LEFT" or "RIGHT" or "UP" or "DOWN")) k = L.T("setas");
            else k = string.Join(" ", keys.Select(Short).Distinct());
            res.Add(((mods.Length > 0 ? mods + " + " : "") + k, L.T(label)));
        }
        res.Add((L.T("Win + arrastar"), L.T("Mover janela com o mouse")));
        res.Add((L.T("Win + botão direito"), L.T("Redimensionar com o mouse")));
        res.Add((L.T("Botão direito aqui"), L.T("Menu: pausar, config, sair")));
        return res;
    }
}
