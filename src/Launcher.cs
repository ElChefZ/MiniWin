using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Launcher (Omarchy's "wofi/walker"): a box in the middle of the screen to open apps by typing their name.
/// It only shows when called and goes away when an app opens, Esc is pressed or you click outside.
/// The list comes from Windows' Applications folder (the same items as the Start menu).
/// </summary>
public sealed class Launcher : Layered
{
    sealed class App
    {
        public string Name = "", Folded = "", Target = "";
        public bool IsLink;
    }

    const int WidthL = 560, InputL = 48, RowL = 34, PadL = 18, MaxRows = 8, MaxQuery = 80, MaxAsk = 2000;
    static string UsesFile => Path.Combine(Config.Dir, "launcher.json");

    Config c = null!;
    volatile List<App>? apps;
    volatile bool scanning;
    long lastScan;
    Dictionary<string, int> uses = new();
    List<App> hits = new();
    string query = "";
    int sel;
    bool open;
    RECT rect, mon;
    double s = 1;
    IntPtr prevFg;
    /// <summary>Ask mode: the box asks for a text (Wi-Fi password) instead of searching apps.</summary>
    Action<string>? ask; string askTitle = ""; bool askSecret; int askMin;

    public bool IsOpen => open;

    public Launcher() : base(false, true, true)
    {
        try
        {
            if (File.Exists(UsesFile)) uses = Json.Read<Dictionary<string, int>>(File.ReadAllText(UsesFile)) ?? new();
        }
        catch { uses = new(); }
        StartScan(); // have the list ready for the first time
        AppIcons.Loaded += () => { if (open) PostMessageW(Hwnd, WM_CHAR, IntPtr.Zero, IntPtr.Zero); }; // icons arrived: redraw
    }

    // ---------- open / close

    public void Toggle(Config cfg)
    {
        c = cfg;
        if (open) Close(true); else Open();
    }

    /// <summary>Asks for a text and hands it over on Enter. <paramref name="secret"/> = hidden (•••), for passwords; MiniWin keeps nothing that was typed.</summary>
    public void Ask(Config cfg, string title, Action<string> done, bool secret = true, int minLength = 8)
    {
        c = cfg;
        if (open) Close(false);
        ask = done; askTitle = title; askSecret = secret; askMin = minLength;
        Open();
    }

    void Open()
    {
        prevFg = GetForegroundWindow();
        IntPtr hm;
        if (prevFg != IntPtr.Zero) hm = MonitorFromWindow(prevFg, MONITOR_DEFAULTTONEAREST);
        else { GetCursorPos(out var p); hm = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST); }
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        GetMonitorInfoW(hm, ref mi);
        mon = mi.rcMonitor;
        s = GetDpiForMonitor(hm, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1.0;

        query = ""; sel = 0; scrollRow = 0; open = true;
        if (apps == null || Compat.Tick - lastScan > 30000) StartScan(); // picks up apps installed since
        Filter();
        Draw();
        WindowManager.ForceForeground(Hwnd);
        SetFocus(Hwnd);
    }

    void Close(bool restoreFocus)
    {
        if (!open) return;
        open = false; // before hiding: hiding fires WM_KILLFOCUS
        ask = null; query = "";
        Hide();
        if (restoreFocus && prevFg != IntPtr.Zero && IsWindow(prevFg)) WindowManager.ForceForeground(prevFg);
    }

    /// <summary>A click outside the box closes it (even if Windows didn't give it the focus).</summary>
    public void ClickAt(POINT p) { if (open && !rect.Contains(p)) Close(false); }

    // ---------- keyboard and mouse

    protected override void OnKey(uint msg, int code)
    {
        if (msg == WM_KILLFOCUS) { Close(false); return; }
        if (msg == WM_CHAR && code == 0) { if (open) { Filter(); Draw(); } return; } // the app list is ready
        if (!open) return;
        if (msg == WM_KEYDOWN)
        {
            switch (code)
            {
                case 0x1B: Close(true); break;                                                  // Esc
                case 0x0D: Launch(); break;                                                     // Enter
                case 0x25: Move(-1); break;                                                     // ←
                case 0x27: case 0x09: Move(1); break;                                           // → / Tab
                case 0x26: MoveRow(-1); break;                                                  // ↑
                case 0x28: MoveRow(1); break;                                                   // ↓
            }
            return;
        }
        if (code == 8) { if (query.Length == 0) return; query = query.Substring(0, query.Length - 1); } // Backspace
        else if (code == 0x7F) query = "";                                                            // Ctrl+Backspace
        else if (code == 0x16) { string clip = Paste(); if (clip.Length == 0) return; query += clip; if (query.Length > Limit) query = query.Substring(0, Limit); } // Ctrl+V
        else if (code >= 0x20) { if (query.Length >= Limit) return; query += (char)code; }
        else return;
        sel = 0; scrollRow = 0;
        Filter();
        Draw();
    }

    void Move(int step)
    {
        if (!Grid || hits.Count == 0) return;
        int to = sel + step;
        if (to < 0 || to >= hits.Count) { if (Math.Abs(step) == 1) return; to = Compat.Clamp(to, 0, hits.Count - 1); }
        if (to == sel) return;
        sel = to;
        KeepVisible();
        Draw();
    }

    /// <summary>App search: up to 80 characters. Plain text question (note, to-do, city): up to 2000.</summary>
    int Limit => ask != null && !askSecret ? MaxAsk : MaxQuery;

    /// <summary>Clipboard text on a single line (line breaks become spaces).</summary>
    string Paste()
    {
        string res = "";
        try
        {
            if (!OpenClipboard(Hwnd)) return "";
            try
            {
                IntPtr h = GetClipboardData(13 /*CF_UNICODETEXT*/);
                if (h != IntPtr.Zero)
                {
                    IntPtr ptr = GlobalLock(h);
                    if (ptr != IntPtr.Zero) { res = Marshal.PtrToStringUni(ptr) ?? ""; GlobalUnlock(h); }
                }
            }
            finally { CloseClipboard(); }
        }
        catch (Exception e) { Log.Write("paste: " + e.Message); }
        return res.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
    }

    protected override void OnClick(int x, int y)
    {
        if (!open || !Grid) return;
        int i = CellAt(x, y);
        if (i >= 0) { sel = i; Launch(); }
    }

    // ---------- app grid (all apps, like Omarchy's launcher)

    const int GridCols = 7, GridRows = 4, CellWL = 128, CellHL = 112, IconL = 48, FootL = 30;
    int scrollRow, gridTop;

    /// <summary>true = showing the app grid; false = asking for a text (password, city, to-do).</summary>
    bool Grid => ask == null;

    int Cols => Math.Max(3, Math.Min(GridCols, (mon.Width - (int)(80 * s)) / Math.Max(1, (int)(CellWL * s))));

    // The grid is a stack of lines: a category title (short) or a row of apps (tall).
    const int HeadL = 30;
    List<(string title, int start, int count)> sections = new();
    readonly List<(string? head, int start, int count)> lines = new();

    void BuildLines()
    {
        lines.Clear();
        int cols = Cols;
        if (sections.Count == 0)
        {
            for (int i = 0; i < hits.Count; i += cols) lines.Add((null, i, Math.Min(cols, hits.Count - i)));
            return;
        }
        foreach (var sc in sections)
        {
            lines.Add((sc.title, 0, 0));
            for (int i = 0; i < sc.count; i += cols) lines.Add((null, sc.start + i, Math.Min(cols, sc.count - i)));
        }
    }

    int LineH(int l) => (int)((lines[l].head != null ? HeadL : CellHL) * s);
    int ViewH => GridRows * (int)(CellHL * s);

    /// <summary>Lines that fully fit on screen from the current scroll position, with the position of each.</summary>
    List<(int line, int y)> Shown()
    {
        var res = new List<(int, int)>();
        int y = 0, view = ViewH;
        for (int l = Math.Max(0, scrollRow); l < lines.Count; l++)
        {
            int lh = LineH(l);
            if (y + lh > view) break;
            res.Add((l, y)); y += lh;
        }
        return res;
    }

    /// <summary>Last useful scroll position: from there the end of the list is fully visible.</summary>
    int MaxScroll()
    {
        int acc = 0, l = lines.Count;
        while (l > 0 && acc + LineH(l - 1) <= ViewH) { acc += LineH(l - 1); l--; }
        return Math.Max(0, l);
    }

    int LineOf(int index)
    {
        for (int l = 0; l < lines.Count; l++)
            if (lines[l].head == null && index >= lines[l].start && index < lines[l].start + lines[l].count) return l;
        return -1;
    }

    int CellAt(int x, int y)
    {
        int cellW = (int)(CellWL * s), pad = (int)(PadL * s);
        if (x < pad || y < gridTop) return -1;
        int col = (x - pad) / cellW;
        if (col >= Cols) return -1;
        foreach (var (l, ly) in Shown())
        {
            if (y < gridTop + ly || y >= gridTop + ly + LineH(l)) continue;
            return lines[l].head == null && col < lines[l].count ? lines[l].start + col : -1;
        }
        return -1;
    }

    /// <summary>Keeps the chosen app in view while moving with the arrows.</summary>
    void KeepVisible()
    {
        int l = LineOf(sel);
        if (l < 0) return;
        if (l <= scrollRow) { scrollRow = l > 0 && lines[l - 1].head != null ? l - 1 : l; return; } // bring the title along
        int guard = lines.Count;
        while (guard-- > 0 && !Shown().Any(v => v.line == l)) scrollRow++;
    }

    /// <summary>↑ / ↓: the app row above or below, same column (skips titles).</summary>
    void MoveRow(int dir)
    {
        if (!Grid || hits.Count == 0) return;
        int l = LineOf(sel);
        if (l < 0) return;
        int col = sel - lines[l].start;
        for (int n = l + dir; n >= 0 && n < lines.Count; n += dir)
        {
            if (lines[n].head != null) continue;
            sel = lines[n].start + Math.Min(col, lines[n].count - 1);
            KeepVisible();
            Draw();
            return;
        }
    }

    protected override void OnWheel(int delta)
    {
        if (!open || !Grid) return;
        scrollRow = Compat.Clamp(scrollRow - Math.Sign(delta), 0, MaxScroll());
        Draw();
    }

    protected override void OnMouse(uint msg)
    {
        if (!open || !Grid) return;
        GetCursorPos(out var p);
        int i = CellAt(p.X - rect.Left, p.Y - rect.Top);
        if (msg == WM_MOUSEMOVE)
        {
            if (i >= 0 && i != sel && (p.X != lastMouse.X || p.Y != lastMouse.Y)) { sel = i; Draw(); }
            lastMouse = p;
        }
        else if (msg == WM_RBUTTONUP && i >= 0)
        {
            // right-click: pins (or unpins) the app in the panel
            Pins.Toggle(hits[i].Name, hits[i].Target, hits[i].IsLink);
            sel = i;
            Draw();
        }
    }
    POINT lastMouse;

    /// <summary>Opens a Start menu app (or a .lnk shortcut).</summary>
    public static void Start(string target, bool isLink)
    {
        if (isLink) ShellExecuteW(IntPtr.Zero, "open", target, null, null, SW_SHOWNORMAL);
        else ShellExecuteW(IntPtr.Zero, "open", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            "\"shell:AppsFolder\\" + target + "\"", null, SW_SHOWNORMAL);
    }

    unsafe void DrawGrid()
    {
        var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
        int cols = Cols, cellW = (int)(CellWL * s), cellH = (int)(CellHL * s), pad = (int)(PadL * s), inH = (int)(InputL * s), foot = (int)(FootL * s), icon = (int)(IconL * s);
        BuildLines();
        int maxScroll = MaxScroll();
        scrollRow = Compat.Clamp(scrollRow, 0, maxScroll);
        gridTop = inH + pad / 2;
        int w = pad * 2 + cols * cellW, h = gridTop + GridRows * cellH + foot;
        rect = RECT.XYWH(mon.Left + (mon.Width - w) / 2, mon.Top + (mon.Height - h) / 2, w, h);
        var bg = Theme.Sheet(0xF2);
        string q = query.Trim();
        string? note = apps == null ? L.T("Carregando apps…") : hits.Count == 0 && q.Length > 0 ? L.T("Executar") + ": " + q : null;
        var vis = Shown();
        int iconTop = (int)(12 * s), nameGap = (int)(8 * s), headIn = (int)(10 * s);
        var ci = L.Culture;
        const uint Fmt = 0x4 | 0x20 | 0x800 | 0x8000; // VCENTER | SINGLELINE | NOPREFIX | END_ELLIPSIS
        Present(rect, HWND_TOPMOST, (dc, px, W, H) =>
        {
            SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
            SelectObject(dc, Font((int)(17 * s), 400, "Segoe UI"));
            var tr = new RECT(pad + (int)(12 * s), (int)(8 * s), W - pad - (int)(12 * s), inH);
            int caret = tr.Left;
            if (query.Length > 0 && GetTextExtentPoint32W(dc, query, query.Length, out var sz)) caret = Math.Min(tr.Right, tr.Left + sz.cx + Math.Max(1, (int)s));
            DrawTextW(dc, query.Length > 0 ? query : L.T("Buscar apps…"), -1, ref tr, Fmt);
            foreach (var (l, ly) in vis)
            {
                var ln = lines[l];
                if (ln.head != null)
                {
                    // category title: small, upper case, sitting at the bottom (close to its apps)
                    SelectObject(dc, Font((int)(11 * s), 600, "Segoe UI"));
                    var hr = new RECT(pad + headIn, gridTop + ly + (int)(8 * s), W - pad, gridTop + ly + (int)(HeadL * s));
                    DrawTextW(dc, ln.head.ToUpper(ci), -1, ref hr, Fmt);
                    continue;
                }
                SelectObject(dc, Font((int)(12 * s), 400, "Segoe UI"));
                for (int k = 0; k < ln.count; k++)
                {
                    int cx = pad + k * cellW, cy = gridTop + ly;
                    var nr = new RECT(cx + (int)(6 * s), cy + iconTop + icon + nameGap, cx + cellW - (int)(6 * s), cy + cellH - (int)(4 * s));
                    DrawTextW(dc, hits[ln.start + k].Name, -1, ref nr, 0x1 | 0x10 | 0x800 | 0x8000); // CENTER | WORDBREAK | NOPREFIX | END_ELLIPSIS
                }
            }
            if (note != null)
            {
                SelectObject(dc, Font((int)(12 * s), 400, "Segoe UI"));
                var nr = new RECT(pad, gridTop, W - pad, gridTop + cellH);
                DrawTextW(dc, note, -1, ref nr, 0x1 | 0x4 | 0x20 | 0x800 | 0x8000);
            }
            SelectObject(dc, Font((int)(11 * s), 400, "Segoe UI"));
            var fr = new RECT(pad, H - foot, W - pad, H);
            DrawTextW(dc, L.T("Enter abre   ·   Botão direito fixa no painel   ·   Esc fecha"), -1, ref fr, 0x1 | 0x4 | 0x20 | 0x800);
            GdiFlush();
            Compose(px, W, 0, W, 0, gridTop, bg, query.Length > 0 ? 1.0 : 0.45);
            Compose(px, W, 0, W, gridTop, H - foot, bg, 0.92);
            Compose(px, W, 0, W, H - foot, H, bg, 0.45);
            // search box and text cursor
            Wash(px, W, H, new RECT(pad, (int)(8 * s), W - pad, inH), Theme.Hi, Theme.Hi, Theme.Hi, 0.06); // search box
            uint white = Theme.FgPremul(1);
            int cwid = Math.Max(1, (int)(1.5 * s));
            for (int y = (int)(8 * s) + (int)((inH - 8 * s) * 0.25); y < (int)(8 * s) + (int)((inH - 8 * s) * 0.75); y++)
                for (int x = caret; x < Math.Min(W, caret + cwid); x++) px[y * W + x] = white;
            foreach (var (l, ly) in vis)
            {
                var ln = lines[l];
                if (ln.head != null)
                {
                    Tint(px, W, pad, W - pad, gridTop + ly, Math.Min(H, gridTop + ly + (int)(HeadL * s)), bg, Theme.Dim.r, Theme.Dim.g, Theme.Dim.b);
                    continue;
                }
                for (int k = 0; k < ln.count; k++)
                {
                    int i = ln.start + k;
                    var a = hits[i];
                    int cx = pad + k * cellW, cy = gridTop + ly;
                    if (i == sel)
                    {
                        // chosen app: name in the active border color and a light background
                        Tint(px, W, cx, Math.Min(W, cx + cellW), cy + iconTop + icon, Math.Min(H, cy + cellH), bg, c1.r, c1.g, c1.b);
                        Wash(px, W, H, new RECT(cx + (int)(4 * s), cy + (int)(4 * s), cx + cellW - (int)(4 * s), cy + cellH - (int)(2 * s)), Theme.Hi, Theme.Hi, Theme.Hi, 0.07);
                    }
                    int ix = cx + (cellW - icon) / 2, iy = cy + iconTop;
                    uint[]? img = AppIcons.Get(a.Target, a.IsLink, icon);
                    if (img != null) Blit(px, W, H, ix, iy, img, icon, 255);
                    else Wash(px, W, H, new RECT(ix + icon / 4, iy + icon / 4, ix + icon * 3 / 4, iy + icon * 3 / 4), Theme.Hi, Theme.Hi, Theme.Hi, 0.10);
                    if (Pins.Contains(a.Target))
                    {
                        // "pinned to the panel" mark
                        int d = Math.Max(4, (int)(6 * s));
                        for (int y = iy; y < iy + d; y++)
                            for (int x = ix + icon; x < ix + icon + d; x++)
                                if (x >= 0 && y >= 0 && x < W && y < H) px[y * W + x] = Grad(c1, c2, 0.5);
                    }
                }
            }
            if (maxScroll > 0)
            {
                // thin scrollbar
                int view = GridRows * cellH, total = 0, before = 0;
                for (int l = 0; l < lines.Count; l++) { if (l < scrollRow) before += LineH(l); total += LineH(l); }
                int th = Math.Max((int)(24 * s), (int)((long)view * view / Math.Max(1, total))), bw = Math.Max(2, (int)(3 * s));
                int ty = gridTop + (int)Math.Min(view - th, (long)before * (view - th) / Math.Max(1, total - view));
                Wash(px, W, H, new RECT(W - bw - (int)(4 * s), ty, W - (int)(4 * s), ty + th), Theme.Hi, Theme.Hi, Theme.Hi, 0.35);
            }
        });
    }

    void Launch()
    {
        if (ask != null)
        {
            if (query.Length < askMin) return; // e.g. a Wi-Fi password has at least 8 characters
            var done = ask; string text = query;
            Close(true);
            done(text);
            return;
        }
        if (hits.Count == 0)
        {
            // nothing found: run the text as a command (like Win+R): "notepad", a website, a folder…
            string q = query.Trim();
            if (q.Length == 0) return;
            WindowManager.Exec(q);
            Close(false);
            return;
        }
        var a = hits[Compat.Clamp(sel, 0, hits.Count - 1)];
        // open before closing: MiniWin is still the foreground app, so Windows lets the new app come to the front
        Start(a.Target, a.IsLink);
        Close(false);
        uses.TryGetValue(a.Target, out int n);
        uses[a.Target] = n + 1;
        try { File.WriteAllText(UsesFile, Json.Write(uses)); } catch { }
    }

    // ---------- search

    static string Fold(string t)
    {
        var sb = new StringBuilder(t.Length);
        foreach (char ch in t.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    /// <summary>0 = no match. Start of the name &gt; start of a word &gt; middle &gt; letters in order.</summary>
    static int Score(string name, string q)
    {
        int i = name.IndexOf(q, StringComparison.Ordinal);
        if (i == 0) return 1000 - Math.Min(200, name.Length);
        if (i > 0) return (name[i - 1] == ' ' ? 700 : 400) - Math.Min(200, i);
        int p = 0;
        foreach (char ch in q)
        {
            p = name.IndexOf(ch, p);
            if (p < 0) return 0;
            p++;
        }
        return 100 - Math.Min(90, name.Length);
    }

    void Filter()
    {
        var list = apps;
        if (list == null || ask != null) { hits = new(); sections = new(); return; }
        string q = Fold(query.Trim());
        int Used(App a) => uses.TryGetValue(a.Target, out int n) ? n : 0;
        if (q.Length == 0)
        {
            // no text: a row with the most used, then the apps by category (Windows tools last)
            var res = new List<App>(); var secs = new List<(string, int, int)>();
            var top = list.Where(a => Used(a) > 0).OrderByDescending(Used).ThenBy(a => a.Folded, StringComparer.Ordinal).Take(Cols).ToList();
            if (top.Count > 0) { secs.Add((L.T("Mais usados"), 0, top.Count)); res.AddRange(top); }
            var byCat = list.GroupBy(Category).ToDictionary(g => g.Key, g => g.OrderByDescending(Used).ThenBy(a => a.Folded, StringComparer.Ordinal).ToList());
            for (int cat = 0; cat < CatNames.Length; cat++)
            {
                if (!byCat.TryGetValue(cat, out var inCat)) continue;
                secs.Add((L.T(CatNames[cat]), res.Count, inCat.Count)); res.AddRange(inCat);
            }
            hits = res; sections = secs;
        }
        else
        {
            hits = list.Select(a => (a, sc: Score(a.Folded, q))).Where(x => x.sc > 0)
                .OrderByDescending(x => x.sc + Math.Min(20, Used(x.a)) * 15).ThenBy(x => x.a.Folded, StringComparer.Ordinal)
                .Select(x => x.a).ToList();
            sections = new();
        }
        if (sel >= hits.Count) sel = Math.Max(0, hits.Count - 1);
    }

    // ---------- categories (with no search text, the grid is split by them)

    static readonly string[] CatNames = { "Internet", "Desenvolvimento", "Criação e mídia", "Jogos", "Trabalho", "Apps", "Windows", "Sistema" };
    const int CatApps = 5, CatWindows = 6, CatSystem = 7;

    static readonly string[][] CatWords =
    {
        // Internet: browsers, chat, e-mail, cloud, assistants
        new[] { "chrome", "brave", "edge", "firefox", "opera", "vivaldi", "tor browser", "whatsapp", "telegram", "discord", "slack", "teams", "zoom", "skype",
                "outlook", "mail", "email", "thunderbird", "messenger", "signal", "anydesk", "teamviewer", "torrent", "qbittorrent", "filezilla", "vpn",
                "onedrive", "dropbox", "google drive", "claude", "chatgpt", "copilot", "perplexity", "gemini", "ollama" },
        // Development
        new[] { "visual studio", "code", "git", "github", "terminal", "powershell", "python", "node", "docker", "wsl", "ubuntu", "postman", "android studio",
                "godot", "unity", "unreal", "jetbrains", "intellij", "pycharm", "rider", "sublime", "notepad++", "cursor", "windsurf", "sql", "mysql",
                "postgres", "pgadmin", "mongodb", "dbeaver", "putty", "winscp", "cmake", "java", "dotnet", "arduino", "vmware", "virtualbox", "idle" },
        // Creative and media
        new[] { "adobe express", "photoshop", "illustrator", "premiere", "after effects", "lightroom", "indesign", "blender", "corel", "gimp", "inkscape",
                "figma", "canva", "krita", "paint", "photo", "photos", "foto", "fotos", "video", "clipchamp", "davinci", "capcut", "obs", "audacity",
                "spotify", "music", "musica", "vlc", "media player", "player", "movies", "filmes", "camera", "gravador", "recorder", "snipping", "captura",
                "armorpaint", "blockbench", "hunyuan", "itunes", "netflix", "youtube", "prime video", "disney" },
        // Games
        new[] { "steam", "epic games", "xbox", "game", "games", "jogo", "jogos", "riot", "battle.net", "gog", "minecraft", "roblox", "solitaire", "paciencia",
                "ubisoft", "ea app", "origin" },
        // Work
        new[] { "word", "excel", "powerpoint", "onenote", "access", "publisher", "office", "microsoft 365", "acrobat", "pdf", "libreoffice", "notion",
                "obsidian", "evernote", "notepad", "bloco de notas", "calculadora", "calculator", "calendario", "calendar", "sticky", "notas autoadesivas",
                "to do", "trello", "project", "visio", "foxit", "sumatra", "kindle", "relogio", "clock" },
    };

    // Windows maintenance tools: hardly anyone opens them day to day, so they go last
    static readonly string[] SystemWords =
    {
        "verifier", "component services", "computer management", "odbc", "iscsi", "registry", "registro", "event viewer", "services", "task scheduler",
        "performance monitor", "resource monitor", "defragment", "disk cleanup", "system information", "system configuration", "memory diagnostic",
        "recovery drive", "command prompt", "prompt de comando", "uninstall", "desinstalar", "character map", "mapa de caracteres", "steps recorder",
        "control panel", "painel de controle", "administrative", "administrativas", "local security", "print management", "firewall", "hyper-v",
        "windows kits", "debug", "object model", "diagram", "readme", "license", "manual", "manuals", "documentation", "help", "ajuda",
    };

    static readonly string[] SystemFolders =
    {
        "{1ac14e77-02e7-4e5d-b744-2eb1ae5198b7}", // System32
        "{d65231b0-b2f1-4857-a4ce-a8e7c6ea7d27}", // SysWOW64
        "{f38bf404-1d43-42f2-9305-67de0b28fc23}", // Windows
    };

    /// <summary>The word appears in the name at the start of a word ("word" does not match "password").</summary>
    static bool HasWord(string name, string word)
    {
        for (int at = name.IndexOf(word, StringComparison.Ordinal); at >= 0; at = name.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            bool startOk = at == 0 || !char.IsLetterOrDigit(name[at - 1]);
            int end = at + word.Length;
            bool endOk = end >= name.Length || !char.IsLetterOrDigit(name[end]);
            if (startOk && endOk) return true;
        }
        return false;
    }

    static int Category(App a)
    {
        string name = a.Folded, target = a.Target.ToLowerInvariant();
        if (SystemFolders.Any(f => target.StartsWith(f, StringComparison.Ordinal)) || target.EndsWith(".msc", StringComparison.Ordinal)
            || SystemWords.Any(w => HasWord(name, w))) return CatSystem;
        for (int i = 0; i < CatWords.Length; i++)
            if (CatWords[i].Any(w => HasWord(name, w))) return i;
        if (target.StartsWith("microsoft.", StringComparison.Ordinal) || target.StartsWith("microsoftwindows.", StringComparison.Ordinal)
            || target.StartsWith("windows.", StringComparison.Ordinal) || target.StartsWith("microsoftcorporationii.", StringComparison.Ordinal)) return CatWindows;
        return CatApps;
    }

    // ---------- app list (in the background)

    void StartScan()
    {
        if (scanning) return;
        scanning = true;
        var t = new Thread(() =>
        {
            try
            {
                var l = ScanAppsFolder();
                if (l.Count == 0) l = ScanStartMenu();
                apps = l;
            }
            catch (Exception e) { Log.Write("launcher: " + e.Message); if (apps == null) { try { apps = ScanStartMenu(); } catch { apps = new(); } } }
            finally
            {
                lastScan = Compat.Tick; scanning = false;
                PostMessageW(Hwnd, WM_CHAR, IntPtr.Zero, IntPtr.Zero); // tell the box (if open) to refresh
            }
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    static bool Skip(string name) =>
        name.Length == 0 || name.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("desinstal", StringComparison.OrdinalIgnoreCase) >= 0;

    static void Add(List<App> list, HashSet<string> seen, string name, string target, bool link)
    {
        name = name.Trim();
        if (Skip(name) || string.IsNullOrWhiteSpace(target) || target.IndexOf('"') >= 0) return;
        string f = Fold(name);
        if (seen.Add(f)) list.Add(new App { Name = name, Folded = f, Target = target, IsLink = link });
    }

    /// <summary>shell:AppsFolder = everything the Start menu shows (regular programs and Store apps).</summary>
    static List<App> ScanAppsFolder()
    {
        var list = new List<App>(); var seen = new HashSet<string>();
        var t = Type.GetTypeFromProgID("Shell.Application");
        if (t == null) return list;
        object? shell = Activator.CreateInstance(t);
        if (shell == null) return list;
        const BindingFlags Call = BindingFlags.InvokeMethod, Get = BindingFlags.GetProperty;
        object? folder = null, items = null;
        try
        {
            folder = t.InvokeMember("NameSpace", Call, null, shell, new object[] { "shell:AppsFolder" });
            items = folder?.GetType().InvokeMember("Items", Call, null, folder, null);
            if (items == null) return list;
            int n = Convert.ToInt32(items.GetType().InvokeMember("Count", Get, null, items, null));
            for (int i = 0; i < n; i++)
            {
                object? it = items.GetType().InvokeMember("Item", Call, null, items, new object[] { i });
                if (it == null) continue;
                string name = it.GetType().InvokeMember("Name", Get, null, it, null) as string ?? "";
                string path = it.GetType().InvokeMember("Path", Get, null, it, null) as string ?? "";
                Add(list, seen, name, path, false);
                Marshal.ReleaseComObject(it);
            }
        }
        finally { Com.Free(items, folder, shell); }
        return list;
    }

    /// <summary>Fallback: the shortcuts (.lnk) in the Start menu folders.</summary>
    static List<App> ScanStartMenu()
    {
        var list = new List<App>(); var seen = new HashSet<string>();
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) })
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var f in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                    Add(list, seen, Path.GetFileNameWithoutExtension(f), f, true);
            }
            catch { }
        }
        return list;
    }

    // ---------- drawing

    unsafe void Draw()
    {
        if (Grid) { DrawGrid(); return; }
        var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
        int b = Math.Max(1, (int)Math.Round(c.BorderSize * s));
        int w = Math.Min((int)(WidthL * s), mon.Width - (int)(40 * s)), inH = (int)(InputL * s), rowH = (int)(RowL * s), pad = (int)(PadL * s);
        string q = query.Trim();
        // single notice line when there is no result: "Loading…" or "Run: text"
        string shownText = ask != null && askSecret ? new string('\u2022', query.Length) : query;
        string? note = ask != null || hits.Count > 0 ? null : apps == null ? L.T("Carregando apps…") : q.Length > 0 ? L.T("Executar") + ": " + q : null;
        int rows = hits.Count > 0 ? hits.Count : note != null ? 1 : 0;
        int tail = rows > 0 ? pad / 2 : 0;
        int h = inH + rows * rowH + tail;
        // top fixed at 1/4 of the screen: the box grows downwards without the typing line jumping
        rect = RECT.XYWH(mon.Left + (mon.Width - w) / 2, mon.Top + mon.Height / 4, w, h);
        var bg = Theme.Sheet(0xF2);
        var bgSel = ((byte)0x2C, (byte)0x2C, (byte)0x2C, (byte)0xF2);
        const uint Fmt = 0x4 | 0x20 | 0x800 | 0x8000; // VCENTER | SINGLELINE | NOPREFIX | END_ELLIPSIS
        Present(rect, HWND_TOPMOST, (dc, px, W, H) =>
        {
            SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
            SelectObject(dc, Font((int)(19 * s), 400, "Segoe UI"));
            var tr = new RECT(pad, 0, W - pad, inH);
            int caret = pad; bool over = false;
            if (query.Length > 0 && GetTextExtentPoint32W(dc, shownText, shownText.Length, out var sz))
            {
                over = sz.cx > tr.Width; // text longer than the box: show the end, which is where you're typing
                caret = Math.Min(W - pad, pad + sz.cx + Math.Max(1, (int)s));
            }
            DrawTextW(dc, query.Length > 0 ? shownText : ask != null ? askTitle : L.T("Digite para abrir um app"), -1, ref tr, over ? 0x4u | 0x20 | 0x800 | 0x2 : Fmt);
            for (int i = 0; i < rows; i++)
            {
                bool on = hits.Count > 0 && i == sel;
                SelectObject(dc, Font((int)(14 * s), on ? 700 : 400, "Segoe UI"));
                var rr = new RECT(pad, inH + i * rowH, W - pad, inH + (i + 1) * rowH);
                DrawTextW(dc, hits.Count > 0 ? hits[i].Name : note!, -1, ref rr, Fmt);
            }
            GdiFlush();
            Compose(px, W, 0, W, 0, inH, bg, query.Length > 0 ? 1.0 : 0.45);
            for (int i = 0; i < rows; i++)
            {
                bool on = hits.Count > 0 && i == sel;
                Compose(px, W, 0, W, inH + i * rowH, inH + (i + 1) * rowH, on ? bgSel : bg, on ? 1.0 : 0.85);
            }
            if (tail > 0) Compose(px, W, 0, W, inH + rows * rowH, H, bg, 1.0);
            // text cursor
            uint white = Theme.FgPremul(1);
            int cw = Math.Max(1, (int)(1.5 * s));
            for (int y = (int)(inH * 0.28); y < (int)(inH * 0.72); y++)
                for (int x = caret; x < Math.Min(W, caret + cw); x++) px[y * W + x] = white;
            if (rows > 0)
            {
                // thin line separating the typing from the results, and the mark of the chosen line
                uint line = Theme.FgPremul(0.14);
                for (int x = b; x < W - b; x++) px[(inH - 1) * W + x] = line;
                if (hits.Count > 0)
                {
                    int y0 = inH + sel * rowH, mw = Math.Max(2, (int)(3 * s));
                    for (int y = y0; y < Math.Min(H, y0 + rowH); y++)
                        for (int x = b; x < b + mw; x++) px[y * W + x] = Grad(c1, c2, (y - y0) / (double)rowH);
                }
            }
        });
    }
}
