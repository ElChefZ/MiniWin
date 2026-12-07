using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// The always-visible three-line button (top-left corner by default). Clicking opens the panel right
/// below it; dragging moves the button, and its position is saved.
/// </summary>
public sealed class ShortcutMenu
{
    sealed class Button : Layered
    {
        readonly ShortcutMenu o;
        bool down, dragged; POINT start, origin;
        // last drawing, to repeat it for the click "press"
        RECT lastR; double lastS = 1; Config? lastC;
        public Button(ShortcutMenu o) : base(false, true) { this.o = o; }

        protected override void OnMouse(uint msg)
        {
            GetCursorPos(out var p);
            if (msg == WM_LBUTTONDOWN)
            {
                down = true; dragged = false; start = p; origin = o.pos;
                SetCapture(Hwnd);
                Redraw(); // sinks right away: the click is felt
            }
            else if (msg == WM_MOUSEMOVE && down)
            {
                int dx = p.X - start.X, dy = p.Y - start.Y;
                if (!dragged && Math.Abs(dx) + Math.Abs(dy) < 5) return;
                if (!dragged) { dragged = true; o.ClosePanel(); Redraw(); }
                o.MoveTo(new POINT(origin.X + dx, origin.Y + dy));
            }
            else if (msg == WM_RBUTTONUP) { o.ClosePanel(); o.RightClick?.Invoke(); }
            else if (msg == WM_LBUTTONUP && down)
            {
                down = false;
                ReleaseCapture();
                if (dragged) o.SavePos(); else o.Toggle();
                Redraw();
            }
        }

        void Redraw() { if (lastC != null) Draw(lastR, lastS, lastC, o.open); }

        public unsafe void Draw(RECT r, double s, Config c, bool open)
        {
            lastR = r; lastS = s; lastC = c;
            bool pressed = down && !dragged;
            Backdrop();
            Present(r, HWND_TOPMOST, (dc, px, w, h) =>
            {
                // same background as the panel: when open, button and panel read as one piece
                Compose(px, w, 0, w, 0, h, Theme.Bg(0xF2), 1.0);
                GlassFinish(px, w, h, s);
                // pressed: a light shade and the lines shrink a little, like a real button sinking
                if (pressed) Wash(px, w, h, new RECT(0, 0, w, h), Theme.Hi, Theme.Hi, Theme.Hi, 0.10);
                else if (open) Wash(px, w, h, new RECT(0, 0, w, h), Theme.Hi, Theme.Hi, Theme.Hi, 0.04);
                uint white = Theme.FgPremul(pressed ? 0.75 : 1), shade = Premul(0, 0, 0, 0.55);
                // menu icon (three lines)
                int lw = (int)((pressed ? 12 : 14) * s), lx = (w - lw) / 2, lt = Math.Max(2, (int)(1.5 * s)), gap = (int)((pressed ? 4.5 : 5) * s);
                if (Theme.Shadowed) // almost colorless glass: shadow under the lines so they show on any background
                    for (int i = -1; i <= 1; i++)
                        for (int y = h / 2 + i * gap - lt / 2 + 1, n = 0; n < lt; n++, y++)
                            for (int x = lx + 1; x < lx + lw + 1 && x < w; x++) if (y >= 0 && y < h) px[y * w + x] = shade;
                for (int i = -1; i <= 1; i++)
                    for (int y = h / 2 + i * gap - lt / 2, n = 0; n < lt; n++, y++)
                        for (int x = lx; x < lx + lw; x++) if (y >= 0 && y < h) px[y * w + x] = white;
            });
        }
    }

    /// <summary>What the panel shows right now (read from Windows every second while it is open).</summary>
    sealed class Info
    {
        public int WsActive; public bool[] WsUsed = new bool[10];
        public bool HasVol, VolMute, HasMic, MicMute;
        public double Vol, Mic;
        public int Bright = -1, Profile = 1;
        public string? Battery;
        public Power.State? Bat;
        public Hardware.State? Hw;
        public List<TrayIcon> Tray = new();
        public string? NewVersion;
        public bool SessionOpen;
        public string ThemeMode = "liquid";
        public string OutName = "";
        public List<(string id, string name, bool isDefault)> Outs = new();
        public List<(string name, double vol, bool mute)> Apps = new();
        public Sys.Display? Disp;
        public bool HasWifi;
        public List<Wifi.Net> Nets = new();
        public Sys.NetInfo Net = new();
        public string NetKind => Net.Kind;
        public List<(string name, long address)> BtNear = new(); public bool BtScanning;
        public int NoteScroll;
        public int WifiRadio = -1, BtRadio = -1;
        public List<(string name, bool connected)> BtDevs = new();
        public string WeatherText = "", WeatherTip = ""; public bool WeatherSunny;
        public List<(IntPtr hwnd, string title, int ws, bool active, bool visible)> Wins = new();
        public const int MaxWins = 12;
        public List<PinItem> Pins = new();
        public List<(IntPtr hwnd, bool active, bool running)> PinWin = new(); // per pinned app: window a click goes to, whether it is focused, whether it is open
        public double Cpu, Mem;
        public bool MediaHas, MediaPlaying; public string MediaText = "";
        public List<(IntPtr hkl, string name, bool current)> Kbds = new();
        /// <summary>Focus timer: 0 stopped · 1 running · 2 paused · 3 finished; plus its text ("25 min", "18:32").</summary>
        public int FocusState, FocusMinutes = 25; public string FocusText = "";
        public List<TodoItem> Todos = new(); public List<string> NoteItems = new();
        public DateTime CalMonth = DateTime.Today;
        /// <summary>To-do getting a date/alarm from the calendar (null = calendar just for looking) and the date/time picked so far.</summary>
        public TodoItem? PickFor; public DateTime PickWhen;
        /// <summary>true = the shortcut list is showing (decides the title arrow).</summary>
        public bool KeysShown = true;
        /// <summary>List open right now: "out", "mix", "disp", "net", "bt" or null.</summary>
        public string? Expanded;
        public const int MaxItems = 6, MaxNotes = 8;
    }

    sealed class Panel : Layered
    {
        // icons from Windows' own symbol font (Segoe MDL2 Assets)
        const string IcoFont = "Segoe MDL2 Assets";
        static readonly string GKeys = ((char)0xE92E).ToString(); // KeyboardStandard
        static readonly string GUpdate = ((char)0xE896).ToString(); // Download
        const string GLock = "", GSleep = "", GRestart = "", GPower = "",
            GVolume = "", GMute = "", GOutput = "", GMixer = "", GMic = "", GBright = "",
            GDisplay = "", GWifi = "", GEthernet = "", GBluetooth = "", GBattery = "", GEnergy = "", GCloud = "",
            GDown = "", GUp = "", GLeft = "", GRight = "", GPlay = "", GPause = "", GPrev = "", GNext = "",
            GStats = "", GKeyboard = "", GFocus = "", GTodo = "", GNote = "", GCancel = "", GAllApps = "", GBell = "", GBellOff = "", GCalendar = "";

        readonly ShortcutMenu o;
        /// <summary>Clickable areas (panel coordinates) and the action of each.</summary>
        readonly List<(RECT r, string action, string? arg)> cells = new();
        readonly List<(RECT hit, RECT track, string id, double value, bool off)> sliders = new();
        // what to draw (filled in by Build)
        readonly List<(RECT r, string t, int size, int weight, uint fmt)> texts = new();
        readonly List<(RECT r, string g, int size)> glyphs = new();
        readonly List<RECT> dim = new(), accent = new(), chips = new(), guides = new(), marks = new();
        /// <summary>Read-only bars (CPU, memory).</summary>
        readonly List<(RECT track, double value)> meters = new();
        /// <summary>Open app icons: where to draw, which window, and whether dimmed (window on another workspace).</summary>
        readonly List<(RECT r, IntPtr hwnd, bool faded)> appIcons = new();
        readonly List<(RECT r, PinItem pin)> pinDraw = new();
        /// <summary>Gradient underline below the active item (workspace, focused app).</summary>
        readonly List<RECT> unders = new();
        /// <summary>Wrapped text, clipped to its scroll area (notes).</summary>
        readonly List<(RECT r, string t, RECT clip)> wraps = new();
        readonly List<RECT> thumbs = new();
        /// <summary>Areas where the mouse wheel does something (volume on its icon, alarm hour and minute).</summary>
        readonly List<(RECT r, string action, string arg)> wheels = new();
        /// <summary>Pinned apps: where each one is (to click, drag and draw its icon).</summary>
        readonly List<(RECT r, int index)> pinCells = new();
        readonly List<IntPtr> pinWins = new();
        readonly List<RECT> dots = new();
        readonly List<(RECT r, double a)> bars = new();
        readonly List<(RECT r, RECT icon, TrayIcon ic)> trayCells = new();
        int pinDown = -1, pinStartX; bool pinMoved;
        RECT scrollArea; int noteMax;
        public RECT ScrollArea => scrollArea;
        public int NoteMax => noteMax;
        static readonly Dictionary<(string text, int width, int font), int> wrapCache = new();

        /// <summary>Height (px) the text takes when wrapped to the given width.</summary>
        static int MeasureWrap(string text, int width, int fontPx)
        {
            if (wrapCache.TryGetValue((text, width, fontPx), out int h)) return h;
            if (wrapCache.Count > 300) wrapCache.Clear();
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr old = SelectObject(screen, Font(fontPx, 400, "Segoe UI"));
            var rc = new RECT(0, 0, Math.Max(10, width), 0);
            DrawTextW(screen, text, -1, ref rc, 0x400 | 0x10 | 0x800); // CALCRECT | WORDBREAK | NOPREFIX
            SelectObject(screen, old); ReleaseDC(IntPtr.Zero, screen);
            return wrapCache[(text, width, fontPx)] = Math.Max(fontPx, rc.Height);
        }
        readonly List<int> lines = new();
        /// <summary>Tooltips: what shows when the mouse rests on each icon.</summary>
        readonly List<(RECT r, string tip)> tips = new();
        int tipAt = -1;
        int hover = -1;
        string? drag; RECT dragTrack;
        public Panel(ShortcutMenu o) : base(false, true) { this.o = o; }

        public bool Dragging => drag != null || pinDown >= 0;

        int CellAt(int x, int y)
        {
            var p = new POINT(x, y);
            for (int i = 0; i < cells.Count; i++) if (cells[i].r.Contains(p)) return i;
            return -1;
        }

        double Frac(int x) => Compat.Clamp((x - dragTrack.Left) / (double)Math.Max(1, dragTrack.Width), 0, 1);

        protected override void OnClick(int x, int y)
        {
            var p = new POINT(x, y);
            foreach (var tc in trayCells)
                if (tc.r.Contains(p))
                {
                    // tray icon: the app gets the click as if it were in the Windows tray
                    GetCursorPos(out var at); var icn = tc.ic;
                    o.ClosePanel();
                    TrayHost.Click(icn, false, at);
                    return;
                }
            foreach (var pc in pinCells)
                if (pc.r.Contains(p))
                {
                    // pinned app: releasing without moving opens it; dragging sideways reorders
                    pinDown = pc.index; pinStartX = x; pinMoved = false;
                    SetCapture(Hwnd);
                    return;
                }
            foreach (var sl in sliders)
                if (sl.hit.Contains(p))
                {
                    // drag starts: the mouse stays "captured" by the bar until the button is released
                    drag = sl.id; dragTrack = sl.track;
                    SetCapture(Hwnd);
                    o.Slide(sl.id, Frac(x));
                    return;
                }
            int i = CellAt(x, y);
            if (i < 0) return;
            if (cells[i].action.StartsWith("ctl:", StringComparison.Ordinal)) o.Control(cells[i].action, cells[i].arg); // a setting: the panel stays open
            else o.Activate(cells[i].action, cells[i].arg);
        }

        protected override void OnMouse(uint msg)
        {
            if (msg == WM_LBUTTONUP)
            {
                if (pinDown >= 0)
                {
                    int which = pinDown; bool moved = pinMoved;
                    pinDown = -1; ReleaseCapture();
                    if (moved) return;
                    // already open: go to its window; closed: open it
                    IntPtr hw = which < pinWins.Count ? pinWins[which] : IntPtr.Zero;
                    if (hw != IntPtr.Zero) o.Activate("win", hw.ToInt64().ToString()); else o.Activate("pin", which.ToString());
                    return;
                }
                EndDrag(); return;
            }
            if (!o.open) return;
            GetCursorPos(out var p);
            int x = p.X - o.panelRect.Left, y = p.Y - o.panelRect.Top;
            if (msg == WM_RBUTTONUP)
            {
                // right-click on a tray icon: opens the app's own menu
                foreach (var tc in trayCells)
                    if (tc.r.Contains(new POINT(x, y))) { var icn = tc.ic; o.ClosePanel(); TrayHost.Click(icn, true, p); return; }
                // right-click on a pinned app: unpins it
                foreach (var pc in pinCells) if (pc.r.Contains(new POINT(x, y))) { Pins.RemoveAt(pc.index); o.DrawPanel(); break; }
                return;
            }
            if (msg != WM_MOUSEMOVE) return;
            if (pinDown >= 0)
            {
                if (Math.Abs(x - pinStartX) > 6) pinMoved = true;
                if (pinMoved && pinCells.Count > 0)
                {
                    int w0 = Math.Max(1, pinCells[0].r.Width);
                    int to = Compat.Clamp((x - pinCells[0].r.Left) / w0, 0, pinCells.Count - 1);
                    if (to != pinDown) { Pins.Move(pinDown, to); pinDown = to; o.DrawPanel(); }
                }
                return;
            }
            if (drag != null) { o.Slide(drag, Frac(x)); return; }
            int i = CellAt(x, y);
            if (i != hover) { hover = i; o.DrawPanel(); }
            int t = -1;
            for (int k = 0; k < tips.Count; k++) if (tips[k].r.Contains(new POINT(x, y))) { t = k; break; }
            if (t != tipAt) { tipAt = t; o.ShowTip(t >= 0 ? tips[t].tip : null, p); }
        }

        /// <summary>Mouse-wheel area under the point (panel coordinates).</summary>
        public bool WheelAt(int x, int y, out string action, out string arg)
        {
            var p = new POINT(x, y);
            foreach (var wl in wheels) if (wl.r.Contains(p)) { action = wl.action; arg = wl.arg; return true; }
            action = arg = "";
            return false;
        }

        /// <summary>Slider under the point (panel coordinates), for the mouse wheel.</summary>
        public bool SliderAt(int x, int y, out string id, out double value)
        {
            var p = new POINT(x, y);
            foreach (var sl in sliders) if (sl.hit.Contains(p)) { id = sl.id; value = sl.value; return true; }
            id = ""; value = 0;
            return false;
        }

        void EndDrag() { if (pinDown >= 0) { pinDown = -1; ReleaseCapture(); } if (drag == null) return; drag = null; ReleaseCapture(); }
        public void Reset() { hover = -1; tipAt = -1; EndDrag(); }
        public void ResetHover() { hover = -1; tipAt = -1; }

        /// <summary>Height (px) of the top part of the panel in its current state (changes when a list opens).</summary>
        public int Measure(int width, double s, Info nfo) => Build(width, s, nfo);

        /// <summary>Builds everything above the shortcut list and returns the height used.</summary>
        int Build(int width, double s, Info nfo)
        {
            cells.Clear(); sliders.Clear(); texts.Clear(); glyphs.Clear(); dim.Clear(); accent.Clear(); chips.Clear(); guides.Clear(); lines.Clear(); tips.Clear(); marks.Clear(); meters.Clear(); appIcons.Clear(); unders.Clear(); wraps.Clear(); thumbs.Clear(); pinCells.Clear(); pinDraw.Clear(); pinWins.Clear(); dots.Clear(); bars.Clear(); trayCells.Clear(); wheels.Clear();
            scrollArea = default; noteMax = 0;
            int pad = (int)(PadL * s), colW = (int)(ColL * s), head = (int)(HeadL * s);
            int gap = (int)(GapL * s), cg = (int)(ChipGapL * s), inner = (int)(10 * s), ctlH = (int)(CtlL * s);
            int cw = Math.Min(width, pad * 2 + colW) - pad * 2; // the controls use the width of the first column
            const uint Left = 0x4 | 0x20 | 0x800 | 0x8000, Center = Left | 0x1, Right = Left | 0x2; // VCENTER|SINGLELINE|NOPREFIX|END_ELLIPSIS
            int y;

            var now = DateTime.Now; var ci = L.Culture;
            y = (int)(6 * s);
            // 2) workspaces on the left; lock, sleep, restart and shut down (icons only) on the right
            int wsH = (int)(WsL * s), icB = (int)(30 * s);
            string[] sg = { GLock, GSleep, GRestart, GPower }, sa = { "lock", "sleep", "restart", "shutdown" },
                st = { L.T("Bloquear"), L.T("Suspender"), L.T("Reiniciar"), L.T("Desligar") };
            // a single (power) button; clicking shows the four options in the same row (workspaces don't move)
            int sx = pad + cw - sg.Length * icB;
            if (nfo.SessionOpen)
            {
                for (int i = 0; i < sg.Length; i++)
                {
                    var rc = RECT.XYWH(sx + i * icB, y, icB, wsH);
                    cells.Add((rc, sa[i], null)); glyphs.Add((rc, sg[i], 14)); tips.Add((rc, st[i]));
                }
            }
            else
            {
                var rc = RECT.XYWH(pad + cw - icB, y, icB, wsH);
                cells.Add((rc, "ctl:session", null)); glyphs.Add((rc, GPower, 14)); dim.Add(rc);
                tips.Add((rc, L.T("Bloquear") + " · " + L.T("Suspender") + " · " + L.T("Reiniciar") + " · " + L.T("Desligar")));
            }
            int n = 5;
            for (int i = 5; i < 10 && i < nfo.WsUsed.Length; i++) if (nfo.WsUsed[i] || i == nfo.WsActive) n = i + 1;
            int cellW = Math.Min((int)(36 * s), Math.Max(1, (sx - pad - inner) / n));
            for (int i = 0; i < n; i++)
            {
                var rc = RECT.XYWH(pad + i * cellW, y, cellW, wsH);
                bool on = i == nfo.WsActive, used = i < nfo.WsUsed.Length && nfo.WsUsed[i];
                texts.Add((rc, (i + 1).ToString(), 13, on ? 700 : 400, Center));
                cells.Add((rc, "workspace", (i + 1).ToString()));
                if (on) unders.Add(rc); else if (!used) dim.Add(rc);
            }
            y += wsH; lines.Add(y + gap / 2); y += gap;

            // 3) apps: "all apps" button + pinned apps; open windows follow
            {
                int ab = (int)(31 * s), pic = (int)(20 * s);
                var allR = RECT.XYWH(pad, y, ab, ctlH);
                glyphs.Add((allR, GAllApps, 16)); accent.Add(allR);
                marks.Add(new RECT(allR.Left, allR.Top + (int)(3 * s), allR.Right - (int)(3 * s), allR.Bottom - (int)(3 * s)));
                cells.Add((allR, "launcher", null)); tips.Add((allR, L.T("Todos os apps")));
                // a single row, like a dock: pinned apps (click opens or goes to the window; drag reorders; right-click unpins)
                // followed by open windows of apps that are not pinned. Dot = open; line = focused.
                int ax = pad + ab + (int)(4 * s), room = Math.Max(0, (pad + cw - ax) / ab), used = 0;
                for (int i = 0; i < nfo.Pins.Count && used < room; i++, used++)
                {
                    var rc = RECT.XYWH(ax + used * ab, y, ab, ctlH);
                    var pw = i < nfo.PinWin.Count ? nfo.PinWin[i] : default;
                    pinCells.Add((rc, i)); pinWins.Add(pw.hwnd);
                    tips.Add((rc, nfo.Pins[i].Name));
                    pinDraw.Add((RECT.XYWH(rc.Left + (ab - pic) / 2, y + (ctlH - pic) / 2, pic, pic), nfo.Pins[i]));
                    if (pw.active) unders.Add(new RECT(rc.Left, rc.Top, rc.Right, rc.Bottom - (int)(1 * s)));
                    else if (pw.running) dots.Add(rc);
                }
                int wx = ax + used * ab + (used > 0 && nfo.Wins.Count > 0 ? (int)(6 * s) : 0);
                for (int i = 0; i < nfo.Wins.Count && used < room && i < Info.MaxWins && wx + ab <= pad + cw; i++, used++, wx += ab)
                {
                    var wn = nfo.Wins[i];
                    var rc = RECT.XYWH(wx, y, ab, ctlH);
                    cells.Add((rc, "win", wn.hwnd.ToInt64().ToString()));
                    tips.Add((rc, (wn.title.Length > 60 ? wn.title.Substring(0, 60) + "…" : wn.title) + "   ·   " + (wn.ws + 1)));
                    appIcons.Add((RECT.XYWH(rc.Left + (ab - pic) / 2, y + (ctlH - pic) / 2, pic, pic), wn.hwnd, false));
                    if (wn.active) unders.Add(new RECT(rc.Left, rc.Top, rc.Right, rc.Bottom - (int)(1 * s)));
                    else dots.Add(rc);
                }
                y += ctlH;
                lines.Add(y + gap / 2); y += gap;
            }

            // 4) control centre
            int icW = (int)(34 * s), valW = (int)(50 * s), th = Math.Max(3, (int)(4 * s)), x0 = pad;
            void Sep() { lines.Add(y + gap / 2); y += gap; }
            void Icon(string g, bool faded, string tip, string? action = null, string? arg = null)
            {
                var ir = new RECT(pad, y, pad + icW - (int)(8 * s), y + ctlH);
                glyphs.Add((ir, g, 15)); if (faded) dim.Add(ir);
                tips.Add((ir, tip));
                if (action != null) cells.Add((ir, action, arg));
            }
            void Track(string id, int left, double v, bool off)
            {
                var track = new RECT(left, y + ctlH / 2 - th / 2, pad + cw - valW - inner, y + ctlH / 2 - th / 2 + th);
                sliders.Add((new RECT(track.Left - inner / 2, y, track.Right + inner / 2, y + ctlH), track, id, v, off));
                var vr = new RECT(pad + cw - valW, y, pad + cw, y + ctlH);
                texts.Add((vr, (int)Math.Round(v * 100) + "%", 12, 700, Right));
                if (off) dim.Add(vr);
            }
            void Item(string? action, string? arg, string name, string right, int state) // 0 dimmed · 1 normal · 2 in use
            {
                if (action != null) cells.Add((new RECT(pad, y, pad + cw, y + ctlH), action, arg));
                var nr = new RECT(x0 + inner, y, pad + cw - valW - inner, y + ctlH);
                var rr = new RECT(pad + cw - valW - inner, y, pad + cw, y + ctlH);
                texts.Add((nr, name, 12, state == 2 ? 700 : 400, Left));
                if (right.Length > 0) texts.Add((rr, right, 11, state == 2 ? 700 : 400, Right));
                if (state == 2) { accent.Add(nr); accent.Add(rr); } else { dim.Add(rr); if (state == 0) dim.Add(nr); }
                y += ctlH;
            }
            void ItemX(string action, string arg, string delAction, string name, int state)
            {
                // item with an "x" on the right to delete it (the x comes first in the cell list so it wins the click)
                var xr = new RECT(pad + cw - icB, y, pad + cw, y + ctlH);
                cells.Add((xr, delAction, arg)); glyphs.Add((xr, GCancel, 8)); dim.Add(xr);
                cells.Add((new RECT(pad, y, xr.Left, y + ctlH), action, arg));
                var nr = new RECT(x0 + inner, y, xr.Left - inner / 2, y + ctlH);
                texts.Add((nr, name, 12, 400, Left));
                if (state == 0) dim.Add(nr);
                y += ctlH;
            }
            void Guide(int y0) => guides.Add(new RECT(pad, y0 + (int)(5 * s), pad + Math.Max(1, (int)s), y - (int)(5 * s)));
            string open = nfo.Expanded ?? "";

            if (nfo.MediaHas)
            {
                // now playing: play/pause on the icon, previous and next on the right
                Icon(nfo.MediaPlaying ? GPause : GPlay, false, L.T("Tocar / pausar"), "ctl:media", "play");
                var nxR = new RECT(pad + cw - icB, y, pad + cw, y + ctlH); var pvR = new RECT(nxR.Left - icB, y, nxR.Left, y + ctlH);
                glyphs.Add((pvR, GPrev, 11)); cells.Add((pvR, "ctl:media", "prev")); tips.Add((pvR, L.T("Anterior")));
                glyphs.Add((nxR, GNext, 11)); cells.Add((nxR, "ctl:media", "next")); tips.Add((nxR, L.T("Próxima")));
                var tr = new RECT(pad + icW, y, pvR.Left - inner / 2, y + ctlH);
                texts.Add((tr, nfo.MediaText, 12, 400, Left)); if (!nfo.MediaPlaying) dim.Add(tr);
                tips.Add((tr, L.T("Tocando agora") + ": " + nfo.MediaText));
                y += ctlH;
            }
            if (nfo.MediaHas) Sep();

            {
            int hh = (int)(22 * s);
            // thin row just above the icons, same type and same gray: date on the left, weather in the middle, time on the right
            string dateText = now.ToString("dddd, d MMM", ci);
            if (dateText.Length > 0) dateText = char.ToUpper(dateText[0], ci) + dateText.Substring(1);
            if (nfo.Battery != null) dateText += "   ·   " + nfo.Battery;
            var dateR = new RECT(pad, y, pad + cw / 2 - (int)(36 * s), y + hh);
            texts.Add((dateR, dateText, 12, 400, Left)); dim.Add(dateR);
            cells.Add((dateR, "ctl:expand", "cal")); tips.Add((dateR, L.T("Calendário")));
            // weather in the middle: icon + temperature (click picks the city; with no city only the icon shows and nothing uses the internet)
            int wxG = (int)(20 * s), wxT = nfo.WeatherText.Length > 0 ? (int)(30 * s) : 0;
            int wxL = pad + (cw - wxG - wxT) / 2;
            var wxR = new RECT(wxL - (int)(6 * s), y, wxL + wxG + wxT + (int)(6 * s), y + hh);
            var wxGlyph = new RECT(wxL, y, wxL + wxG, y + hh);
            glyphs.Add((wxGlyph, nfo.WeatherText.Length > 0 && nfo.WeatherSunny ? GBright : GCloud, 12)); dim.Add(wxGlyph);
            if (wxT > 0)
            {
                var wt = new RECT(wxGlyph.Right + (int)(2 * s), y, wxGlyph.Right + wxT, y + hh);
                texts.Add((wt, nfo.WeatherText, 12, 400, Left)); dim.Add(wt);
            }
            cells.Add((wxR, "ctl:city", null)); tips.Add((wxR, nfo.WeatherTip));
            var clockR = new RECT(pad + cw / 2 + (int)(36 * s), y, pad + cw, y + hh);
            texts.Add((clockR, now.ToString("HH:mm", ci), 12, 400, Right)); dim.Add(clockR);
            cells.Add((clockR, "ctl:expand", "cal")); tips.Add((clockR, L.T("Calendário")));
            y += hh;
            }
            // 5) a row of icons: each opens its own list right below (one at a time). The current value shows in the tooltip.
            string[] prof = { L.T("Economia"), L.T("Equilibrado"), L.T("Desempenho") };
            var curNet = nfo.Nets.FirstOrDefault(x => x.Connected);
            bool cable = nfo.NetKind == "Ethernet", btOff = nfo.BtRadio == 0;
            var btOn = nfo.BtDevs.Where(x => x.connected).Select(x => x.name).ToList();
            int pending = nfo.Todos.Count(t => !t.Done);
            var tools = new List<(string id, string g, string tip, string val, bool on)>();
            if (nfo.HasVol) tools.Add(("vol", nfo.VolMute ? GMute : GVolume, L.T("Volume"), nfo.VolMute ? L.T("Mudo") : (int)Math.Round(nfo.Vol * 100) + "%", !nfo.VolMute));
            if (nfo.HasMic) tools.Add(("mic", GMic, L.T("Microfone"), nfo.MicMute ? L.T("Mudo") : (int)Math.Round(nfo.Mic * 100) + "%", !nfo.MicMute));
            if (nfo.Bright >= 0) tools.Add(("bright", GBright, L.T("Brilho"), nfo.Bright + "%", true));
            if (nfo.Disp != null) tools.Add(("disp", GDisplay, L.T("Tela"), nfo.Disp.W + " × " + nfo.Disp.H + "   ·   " + nfo.Disp.Hz + " Hz", true));
            if (nfo.HasWifi || nfo.NetKind.Length > 0)
                tools.Add(("net", curNet == null && cable ? GEthernet : GWifi, L.T("Rede"),
                    curNet != null ? curNet.Ssid + "   ·   " + curNet.Signal + "%" : cable ? "Ethernet" : nfo.WifiRadio == 0 ? L.T("Desligado") : L.T("Desconectado"), curNet != null || cable));
            if (nfo.BtRadio >= 0 || nfo.BtDevs.Count > 0)
                tools.Add(("bt", GBluetooth, "Bluetooth", btOff ? L.T("Desligado") : btOn.Count > 0 ? string.Join(", ", btOn) : L.T("Ligado"), !btOff));
            if (nfo.Kbds.Count >= 2) tools.Add(("kbd", GKeyboard, L.T("Teclado"), nfo.Kbds.FirstOrDefault(k => k.current).name ?? nfo.Kbds[0].name, true));
            tools.Add(("power", nfo.Bat != null ? GBattery : GEnergy, nfo.Bat != null ? L.T("Bateria") : L.T("Sistema"), prof[Compat.Clamp(nfo.Profile, 0, 2)], true));
            tools.Add(("focus", GFocus, L.T("Timer de foco"), nfo.FocusState == 2 ? L.T("pausado ") + nfo.FocusText : nfo.FocusText, true));
            tools.Add(("todo", GTodo, L.T("Tarefas"), pending > 0 ? pending.ToString() : "", true));
            tools.Add(("note", GNote, L.T("Notas"), nfo.NoteItems.Count > 0 ? nfo.NoteItems.Count.ToString() : "", true));
            tools.Add(("cal", GCalendar, L.T("Calendário"), "", true));
            if (nfo.NewVersion != null) tools.Add(("update", GUpdate, L.T("Atualização disponível"), "v" + nfo.NewVersion + "   ·   " + L.T("clique para atualizar"), true));
            if (nfo.Tray.Count > 0) tools.Add(("tray", GUp, L.T("Bandeja"), nfo.Tray.Count.ToString(), true));
            tools.Add(("keys", GKeys, L.T("Atalhos"), "", true));
            // CPU and memory, very small at the end of the row (two lines), so they don't need a row of their own
            int statsW = (int)(54 * s);
            var cpuR = new RECT(pad + cw - statsW, y + (int)(3 * s), pad + cw, y + ctlH / 2);
            var ramR = new RECT(cpuR.Left, y + ctlH / 2, pad + cw, y + ctlH - (int)(3 * s));
            texts.Add((cpuR, "CPU " + (int)Math.Round(nfo.Cpu * 100) + "%", 10, 400, Right)); dim.Add(cpuR);
            texts.Add((ramR, "RAM " + (int)Math.Round(nfo.Mem * 100) + "%", 10, 400, Right)); dim.Add(ramR);
            tips.Add((new RECT(cpuR.Left, y, pad + cw, y + ctlH), L.T("Uso de CPU e memória")));
            int tw = Math.Min((int)(44 * s), (cw - statsW) / tools.Count);
            for (int i = 0; i < tools.Count; i++)
            {
                var t = tools[i];
                var rc = RECT.XYWH(pad + i * tw, y, tw, ctlH);
                cells.Add((rc, "ctl:expand", t.id));
                bool wheel = t.id is "vol" or "mic" or "bright";
                if (wheel) wheels.Add((rc, "ctl:step", t.id)); // mouse wheel over the icon adjusts without opening
                tips.Add((rc, (t.val.Length > 0 ? t.tip + "   ·   " + t.val : t.tip) + (wheel ? "   ·   " + L.T("Roda do mouse ajusta") : "")));
                if (t.id == "focus" && nfo.FocusState is 1 or 2)
                {
                    // running: the time shows in place of the icon
                    texts.Add((rc, nfo.FocusText, 10, 700, Center));
                    if (nfo.FocusState == 1) accent.Add(rc); else dim.Add(rc);
                }
                else
                {
                    glyphs.Add((rc, t.g, 15));
                    if (open == t.id || t.id == "update") accent.Add(rc); else dim.Add(rc); // quiet row, same gray as CPU and RAM
                    if (t.id == "update") dots.Add(rc); // little dot: there's something new
                }
                if (open == t.id) marks.Add(new RECT(rc.Left + (int)(3 * s), rc.Top + (int)(3 * s), rc.Right - (int)(3 * s), rc.Bottom - (int)(3 * s)));
            }
            y += ctlH;
            int toolAt = tools.FindIndex(t => t.id == open);
            int capH = (int)(22 * s);
            if (toolAt >= 0)
            {
                // small title of the open list
                int y0 = y;
                var capR = new RECT(pad + inner, y, pad + cw, y + capH);
                texts.Add((capR, tools[toolAt].tip.ToUpper(ci), 10, 700, Left)); dim.Add(capR);
                y += capH;
                if (open == "keys")
                {
                    // shortcuts: the list follows right below; the app version sits here, discreetly
                    var vr = new RECT(pad + cw / 3, y0, pad + cw, y);
                    // theme: the three glass themes on top (liquid is the default), dark and automatic below
                    string[] tm = { "liquid", "pearl", "frosted", "dark", "auto" };
                    string[] tn = { L.T("Líquido"), L.T("Pérola"), L.T("Fosco"), L.T("Escuro"), L.T("Automático") };
                    string curTheme = nfo.ThemeMode switch { "clear" => "frosted", "light" => "pearl", _ => nfo.ThemeMode };
                    if (Array.IndexOf(tm, curTheme) < 0) curTheme = "liquid";
                    int tLeft = pad + cw / 5;
                    var tl = new RECT(pad + inner, y, tLeft, y + ctlH);
                    texts.Add((tl, L.T("Tema"), 12, 400, Left)); dim.Add(tl);
                    int tw0 = (pad + cw - tLeft) / 3;
                    for (int i = 0; i < tm.Length; i++)
                    {
                        int col = i % 3, ry = y + (i / 3) * ctlH;
                        var cr = new RECT(tLeft + col * tw0, ry + (int)(3 * s), tLeft + (col + 1) * tw0 - (int)(4 * s), ry + ctlH - (int)(3 * s));
                        bool on = curTheme == tm[i];
                        cells.Add((cr, "ctl:theme", tm[i])); chips.Add(cr);
                        texts.Add((cr, tn[i], 12, on ? 600 : 400, Center));
                        if (on) { accent.Add(cr); marks.Add(cr); }
                    }
                    y += ctlH * 2;
                    texts.Add((vr, L.T("Win = tecla Windows") + "   ·   v" + Program.Version + (nfo.NewVersion != null ? "  →  v" + nfo.NewVersion : ""), 10, 400, Right)); dim.Add(vr);
                    return y;
                }
                switch (open)
                {
                    case "tray":
                        {
                            // Windows tray mini apps: icons only, in a grid; left and right click go to the app
                            int tcell = (int)(30 * s), tic = (int)(16 * s), perRow = Math.Max(1, (cw - inner) / tcell);
                            for (int i = 0; i < nfo.Tray.Count && i < 48; i++)
                            {
                                var ti = nfo.Tray[i];
                                int col = i % perRow;
                                if (i > 0 && col == 0) y += tcell;
                                var rc = RECT.XYWH(pad + inner + col * tcell, y, tcell, tcell);
                                trayCells.Add((rc, RECT.XYWH(rc.Left + (tcell - tic) / 2, rc.Top + (tcell - tic) / 2, tic, tic), ti));
                                cells.Add((rc, "tray", null)); // only for the hover highlight; the click is handled earlier
                                if (ti.Tip.Length > 0) tips.Add((rc, ti.Tip.Length > 80 ? ti.Tip.Substring(0, 80) + "…" : ti.Tip));
                            }
                            if (nfo.Tray.Count > 0) y += tcell;
                        }
                        break;
                    case "vol":
                        {
                            // volume: slider, mute, audio output and per-app volume, all in one place
                            Track("vol", pad + inner, nfo.Vol, nfo.VolMute); y += ctlH;
                            Item("ctl:mute", "vol", L.T("Mudo"), nfo.VolMute ? "ON" : "OFF", nfo.VolMute ? 2 : 0);
                            void Cap(string t)
                            {
                                var cr = new RECT(pad + inner, y, pad + cw, y + capH);
                                texts.Add((cr, t.ToUpper(ci), 10, 700, Left)); dim.Add(cr);
                                y += capH;
                            }
                            if (nfo.Outs.Count > 0) Cap(L.T("Saída de áudio"));
                            for (int i = 0; i < nfo.Outs.Count && i < Info.MaxItems; i++) Item("ctl:out", i.ToString(), nfo.Outs[i].name, "", nfo.Outs[i].isDefault ? 2 : 1);
                            if (nfo.Apps.Count > 0) Cap(L.T("Volume por app"));
                            for (int i = 0; i < nfo.Apps.Count && i < Info.MaxItems; i++)
                            {
                                var ap = nfo.Apps[i]; int nameW = (int)(110 * s);
                                var nr = new RECT(pad + inner, y, pad + nameW, y + ctlH);
                                texts.Add((nr, ap.name, 12, 400, Left)); if (ap.mute) dim.Add(nr);
                                Track("app:" + ap.name, pad + nameW + inner, ap.vol, ap.mute);
                                y += ctlH;
                            }
                        }
                        break;
                    case "mic":
                        Track("mic", pad + inner, nfo.Mic, nfo.MicMute); y += ctlH;
                        Item("ctl:mute", "mic", L.T("Mudo"), nfo.MicMute ? "ON" : "OFF", nfo.MicMute ? 2 : 0);
                        break;
                    case "bright":
                        Track("bright", pad + inner, nfo.Bright / 100.0, false); y += ctlH;
                        break;
                    case "disp":
                        foreach (int hz in nfo.Disp!.Rates) Item("ctl:hz", hz.ToString(), hz + " Hz", "", hz == nfo.Disp.Hz ? 2 : 1);
                        foreach (var (w, h) in nfo.Disp.Sizes) Item("ctl:res", w + "x" + h, w + " × " + h, "", w == nfo.Disp.W && h == nfo.Disp.H ? 2 : 1);
                        break;
                    case "net":
                        if (nfo.WifiRadio >= 0) Item("ctl:radio", "wifi", "Wi-Fi", nfo.WifiRadio == 1 ? "ON" : "OFF", nfo.WifiRadio == 1 ? 2 : 0);
                        if (nfo.Net.Adapter.Length > 0) Item(null, null, nfo.Net.Adapter, nfo.Net.Kind.ToUpper(ci), 1);
                        if (nfo.Net.Ip.Length > 0) Item(null, null, nfo.Net.Ip, "IP", 1);
                        if (nfo.Net.Gateway.Length > 0) Item(null, null, nfo.Net.Gateway, "GATEWAY", 1);
                        if (nfo.Net.Dns.Length > 0) Item(null, null, nfo.Net.Dns, "DNS", 1);
                        if (nfo.Net.Link.Length > 0) Item(null, null, nfo.Net.Link, "LINK", 1);
                        if (nfo.Net.Now.Length > 0) Item(null, null, nfo.Net.Now, L.T("Agora").ToUpper(ci), 1);
                        if (nfo.Net.Total.Length > 0) Item(null, null, nfo.Net.Total, "TOTAL", 1);
                        if (nfo.HasWifi && nfo.WifiRadio != 0)
                        {
                            if (nfo.Nets.Count == 0) Item(null, null, L.T("Procurando redes…"), "", 0);
                            for (int i = 0; i < nfo.Nets.Count && i < Info.MaxItems; i++)
                            {
                                var nt = nfo.Nets[i];
                                Item("ctl:wifi", i.ToString(), nt.Ssid, nt.Signal + "%", nt.Connected ? 2 : nt.Known ? 1 : 0);
                            }
                        }
                        break;
                    case "bt":
                        if (nfo.BtRadio >= 0) Item("ctl:radio", "bt", "Bluetooth", btOff ? "OFF" : "ON", btOff ? 0 : 2);
                        if (!btOff)
                        {
                            void Cap(string t)
                            {
                                var cr = new RECT(pad + inner, y, pad + cw, y + capH);
                                texts.Add((cr, t.ToUpper(ci), 10, 700, Left)); dim.Add(cr);
                                y += capH;
                            }
                            if (nfo.BtDevs.Count > 0) Cap(L.T("Pareados"));
                            for (int i = 0; i < nfo.BtDevs.Count && i < Info.MaxItems; i++)
                                Item(null, null, nfo.BtDevs[i].name, nfo.BtDevs[i].connected ? "●" : "", nfo.BtDevs[i].connected ? 2 : 1);
                            Cap(L.T("Disponíveis"));
                            if (nfo.BtNear.Count == 0) Item(null, null, nfo.BtScanning ? L.T("Procurando aparelhos…") : "—", "", 0);
                            for (int i = 0; i < nfo.BtNear.Count && i < Info.MaxItems; i++)
                                Item("ctl:btpair", nfo.BtNear[i].address.ToString(), nfo.BtNear[i].name, L.T("Parear"), 1);
                        }
                        break;
                    case "kbd":
                        for (int i = 0; i < nfo.Kbds.Count && i < Info.MaxItems; i++) Item("ctl:kbd", i.ToString(), nfo.Kbds[i].name, "", nfo.Kbds[i].current ? 2 : 1);
                        break;
                    case "power":
                        {
                            int rowS = (int)(24 * s), barIn = x0 + inner, span = pad + cw - barIn, bgap = Math.Max(1, (int)(2 * s));
                            string Dur(int sec) => sec / 3600 + "h " + (sec % 3600 / 60).ToString("00");
                            string Gb(long bytes) => (bytes / 1073741824.0).ToString(bytes >= 100L << 30 ? "0" : "0.#", ci);
                            void Row(string name, string value)
                            {
                                var nr = new RECT(barIn, y, pad + cw / 2, y + rowS);
                                var vr = new RECT(pad + cw / 3, y, pad + cw, y + rowS);
                                texts.Add((nr, name, 12, 400, Left)); dim.Add(nr);
                                texts.Add((vr, value, 12, 400, Right));
                                y += rowS;
                            }
                            // reading with a thin bar below it (usage from 0 to 1)
                            void Gauge(string name, string value, double frac)
                            {
                                Row(name, value);
                                meters.Add((new RECT(barIn, y - (int)(2 * s), pad + cw, y - (int)(2 * s) + Math.Max(2, (int)(2 * s))), frac));
                                y += (int)(5 * s);
                            }
                            void Caption(string t)
                            {
                                var cr = new RECT(barIn, y, pad + cw, y + capH);
                                texts.Add((cr, t.ToUpper(ci), 10, 600, Left)); dim.Add(cr);
                                y += capH;
                            }
                            if (nfo.Bat is Power.State bt)
                            {
                                // laptop: charge, battery size and health, last 24 hours and the last sleep
                                string status = bt.Charging ? L.T("Carregando") : bt.OnAc ? (bt.Percent >= 99 ? L.T("Carga completa") : L.T("Na tomada")) : L.T("Na bateria");
                                var pr = new RECT(barIn, y, barIn + (int)(64 * s), y + ctlH);
                                texts.Add((pr, bt.Percent + "%", 20, 600, Left));
                                var sr = new RECT(pr.Right, y, pad + cw, y + ctlH);
                                texts.Add((sr, status.ToUpper(ci) + (bt.IsDemo ? "   ·   DEMO" : ""), 10, 600, Left)); dim.Add(sr);
                                string eta = bt.SecondsToFull > 0 ? Dur(bt.SecondsToFull) + " " + L.T("até encher") : bt.SecondsLeft > 0 ? Dur(bt.SecondsLeft) + " " + L.T("restantes") : "";
                                if (eta.Length > 0) texts.Add((new RECT(pad + cw / 2, y, pad + cw, y + ctlH), eta, 12, 400, Right));
                                y += ctlH;
                                meters.Add((new RECT(barIn, y + (int)(2 * s), pad + cw, y + (int)(2 * s) + Math.Max(3, (int)(4 * s))), bt.Percent / 100.0));
                                y += (int)(14 * s);
                                if (bt.FullMWh > 0) Row(L.T("Capacidade"), (bt.FullMWh / 1000.0).ToString("0.#", ci) + " Wh");
                                if (bt.FullMWh > 0 && bt.DesignMWh > 0)
                                    Row(L.T("Saúde"), Math.Min(100, (int)Math.Round(bt.FullMWh * 100.0 / bt.DesignMWh)) + "%" + (bt.Cycles > 0 ? "   ·   " + bt.Cycles + " " + L.T("ciclos") : ""));
                                if (Math.Abs(bt.RateMW) >= 100) Row(bt.RateMW > 0 ? L.T("Carregando a") : L.T("Consumo"), (Math.Abs(bt.RateMW) / 1000.0).ToString("0.0", ci) + " W");
                                // last 24 hours: one bar per hour (bright = plugged in, dim = on battery); the line below is screen-on time
                                Caption(L.T("Últimas 24 horas"));
                                int histH = (int)(30 * s);
                                for (int i = 0; i < 24; i++)
                                {
                                    int bx0 = barIn + span * i / 24, bx1 = barIn + span * (i + 1) / 24 - bgap;
                                    double lv = bt.Level[i];
                                    int bh = lv < 0 ? Math.Max(1, (int)s) : Math.Max((int)(2 * s), (int)(histH * lv));
                                    bars.Add((new RECT(bx0, y + histH - bh, bx1, y + histH), lv < 0 ? 0.08 : bt.Plugged[i] ? 0.70 : 0.30));
                                    int sw = (int)((bx1 - bx0) * bt.ScreenOn[i]);
                                    if (sw > 0) bars.Add((new RECT(bx0, y + histH + bgap, bx0 + sw, y + histH + bgap + Math.Max(1, (int)(2 * s))), 0.55));
                                }
                                tips.Add((new RECT(barIn, y, pad + cw, y + histH + (int)(6 * s)), L.T("Claro = na tomada · apagado = na bateria · fio = tela ligada")));
                                y += histH + (int)(10 * s);
                                Row(L.T("Tela ligada (24 h)"), bt.ScreenMinutes / 60 + "h " + (bt.ScreenMinutes % 60).ToString("00"));
                                Row(L.T("Usado (24 h)"), bt.Used + "%");
                                if (bt.SleepDrop >= 0)
                                    Row(L.T("Último repouso"), "−" + bt.SleepDrop + "%   ·   " + (bt.SleepHours >= 1 ? bt.SleepHours.ToString("0.#", ci) + " h" : Math.Max(1, (int)Math.Round(bt.SleepHours * 60)) + " min"));
                            }
                            else if (nfo.Hw is Hardware.State hw)
                            {
                                // desktop PC: component summary (processor, graphics card, memory, disks)
                                if (hw.CpuName.Length > 0) Caption(hw.CpuName);
                                Gauge(L.T("Processador"), (int)Math.Round(nfo.Cpu * 100) + "%" + (hw.Cores > 0 ? "   ·   " + hw.Cores + " " + L.T("núcleos") + " / " + hw.Threads + " threads" : ""), nfo.Cpu);
                                if (hw.MemTotal > 0) Gauge(L.T("Memória"), Gb(hw.MemUsed) + " / " + Gb(hw.MemTotal) + " GB", hw.MemUsed / (double)hw.MemTotal);
                                if (hw.GpuName.Length > 0)
                                {
                                    Caption(hw.GpuName);
                                    if (hw.GpuLoad >= 0) Gauge(L.T("Placa de vídeo"), (int)Math.Round(hw.GpuLoad * 100) + "%" + (hw.GpuTemp >= 0 ? "   ·   " + hw.GpuTemp + " °C" : ""), hw.GpuLoad);
                                    if (hw.VramTotal > 0 && hw.VramUsed > 0) Gauge(L.T("Memória de vídeo"), Gb(hw.VramUsed) + " / " + Gb(hw.VramTotal) + " GB", hw.VramUsed / (double)hw.VramTotal);
                                    else if (hw.VramTotal > 0) Row(L.T("Memória de vídeo"), Gb(hw.VramTotal) + " GB");
                                    if (hw.GpuWatts >= 0 || hw.GpuFan >= 0)
                                        Row(L.T("Consumo") + (hw.GpuFan >= 0 ? "   ·   " + L.T("ventoinha") : ""), (hw.GpuWatts >= 0 ? hw.GpuWatts + " W" : "—") + (hw.GpuFan >= 0 ? "   ·   " + hw.GpuFan + "%" : ""));
                                }
                                if (hw.Disks.Count > 0)
                                {
                                    Caption(L.T("Discos"));
                                    foreach (var d in hw.Disks.Take(6))
                                        Gauge(d.name, Gb(d.used) + " / " + Gb(d.total) + " GB", d.used / (double)Math.Max(1, d.total));
                                }
                                var up = hw.Uptime;
                                Row(L.T("Ligado há"), up.TotalDays >= 1 ? (int)up.TotalDays + " d " + up.Hours + " h" : up.Hours + " h " + up.Minutes.ToString("00"));
                            }
                            // the three power profiles side by side
                            Caption(L.T("Perfil de energia"));
                            int pw = span / 3;
                            for (int i = 0; i < 3; i++)
                            {
                                var cr = new RECT(barIn + i * pw, y + (int)(2 * s), barIn + (i + 1) * pw - (i < 2 ? bgap * 2 : 0), y + ctlH - (int)(2 * s));
                                cells.Add((cr, "ctl:profile", i.ToString()));
                                texts.Add((cr, prof[i], 12, i == nfo.Profile ? 600 : 400, Center));
                                chips.Add(cr);
                                if (i == nfo.Profile) { accent.Add(cr); marks.Add(cr); }
                            }
                            y += ctlH;
                        }
                        break;
                    case "focus":
                        Item("ctl:focus", "toggle", L.T(nfo.FocusState == 1 ? "Pausar foco" : nfo.FocusState == 2 ? "Continuar" : "Iniciar"), nfo.FocusState is 1 or 2 ? nfo.FocusText : "", 1);
                        if (nfo.FocusState != 0) Item("ctl:focus", "reset", L.T("Recomeçar"), "", 1);
                        foreach (int m in new[] { 15, 25, 45, 60 }) Item("ctl:focus", m.ToString(), m + " min", "", m == nfo.FocusMinutes ? 2 : 1);
                        break;
                    case "todo":
                        for (int i = 0; i < nfo.Todos.Count && i < Info.MaxNotes; i++)
                        {
                            // to-do: text (click marks it done) · date · alarm bell · x to delete
                            var td = nfo.Todos[i];
                            var due = td.DueTime;
                            var xr = new RECT(pad + cw - icB, y, pad + cw, y + ctlH);
                            cells.Add((xr, "ctl:tododel", i.ToString())); glyphs.Add((xr, GCancel, 8)); dim.Add(xr);
                            var br = new RECT(xr.Left - icB, y, xr.Left, y + ctlH);
                            bool ringing = due != null && td.Alarm && !td.Done;
                            glyphs.Add((br, due != null && td.Alarm ? GBell : GBellOff, 12));
                            if (ringing) accent.Add(br); else dim.Add(br);
                            cells.Add((br, "ctl:todobell", i.ToString())); tips.Add((br, L.T("Alarme: clique para ligar ou desligar")));
                            int dueW = due != null ? (int)(92 * s) : 0;
                            var dr = new RECT(br.Left - dueW, y, br.Left, y + ctlH);
                            if (due != null)
                            {
                                string dt = due.Value.Date == now.Date ? due.Value.ToString("HH:mm", ci) : due.Value.ToString("d MMM HH:mm", ci);
                                texts.Add((dr, dt, 11, 400, Right));
                                if (ringing && due.Value <= now) accent.Add(dr); else dim.Add(dr);
                                cells.Add((dr, "ctl:tododue", i.ToString())); tips.Add((dr, L.T("Data e hora: clique para mudar")));
                            }
                            cells.Add((new RECT(pad, y, dr.Left, y + ctlH), "ctl:todo", i.ToString()));
                            var nr = new RECT(x0 + inner, y, dr.Left - inner / 2, y + ctlH);
                            texts.Add((nr, (td.Done ? "✓  " : "") + td.Text, 12, 400, Left));
                            if (td.Done) dim.Add(nr);
                            y += ctlH;
                        }
                        Item("ctl:todoadd", "", "+  " + L.T("Nova tarefa"), "", 0);
                        break;
                    case "cal":
                        {
                            // month calendar. Setting a to-do date: click the day, adjust the time and Save.
                            bool pick = nfo.PickFor != null;
                            int calRow = (int)(26 * s), dayW = cw / 7;
                            var month = new DateTime(nfo.CalMonth.Year, nfo.CalMonth.Month, 1);
                            if (pick)
                            {
                                var pr0 = new RECT(pad + inner, y, pad + cw, y + calRow);
                                texts.Add((pr0, nfo.PickFor!.Text, 12, 700, Left));
                                y += calRow;
                            }
                            var pr = RECT.XYWH(pad, y, icB, calRow); var nx = RECT.XYWH(pad + cw - icB, y, icB, calRow);
                            glyphs.Add((pr, GLeft, 10)); cells.Add((pr, "ctl:cal", "-1"));
                            glyphs.Add((nx, GRight, 10)); cells.Add((nx, "ctl:cal", "1"));
                            string title = month.ToString("MMMM yyyy", ci);
                            if (title.Length > 0) title = char.ToUpper(title[0], ci) + title.Substring(1);
                            texts.Add((new RECT(pr.Right, y, nx.Left, y + calRow), title, 12, 700, Center));
                            y += calRow;
                            int start = (int)ci.DateTimeFormat.FirstDayOfWeek;
                            for (int i = 0; i < 7; i++)
                            {
                                string dn = ci.DateTimeFormat.AbbreviatedDayNames[(start + i) % 7].TrimEnd('.');
                                var wr = RECT.XYWH(pad + i * dayW, y, dayW, calRow);
                                texts.Add((wr, (dn.Length > 3 ? dn.Substring(0, 3) : dn).ToUpper(ci), 10, 700, Center)); dim.Add(wr);
                            }
                            y += calRow;
                            int offset = ((int)month.DayOfWeek - start + 7) % 7, days = DateTime.DaysInMonth(month.Year, month.Month);
                            for (int d = 1; d <= days; d++)
                            {
                                int idx = offset + d - 1;
                                var dr = RECT.XYWH(pad + (idx % 7) * dayW, y + (idx / 7) * calRow, dayW, calRow);
                                var date = new DateTime(month.Year, month.Month, d);
                                bool today = date == now.Date, chosen = pick && date == nfo.PickWhen.Date;
                                texts.Add((dr, d.ToString(), 12, today || chosen ? 700 : 400, Center));
                                if (chosen) { accent.Add(dr); marks.Add(new RECT(dr.Left + (int)(6 * s), dr.Top + (int)(2 * s), dr.Right - (int)(6 * s), dr.Bottom - (int)(2 * s))); }
                                else if (today) accent.Add(dr);
                                // day with a to-do: a small line under the number
                                if (nfo.Todos.Any(t => !t.Done && t.DueTime is DateTime due && due.Date == date)) unders.Add(new RECT(dr.Left + (int)(6 * s), dr.Top, dr.Right - (int)(6 * s), dr.Bottom - (int)(1 * s)));
                                // setting a date: the click picks the day; just looking: the click creates a to-do for that day
                                cells.Add((dr, pick ? "ctl:calday" : "ctl:calnew", d.ToString()));
                            }
                            y += (offset + days + 6) / 7 * calRow;
                            if (pick)
                            {
                                // hour and minute: arrows or mouse wheel; then Save (turns the alarm on) or No date
                                y += (int)(4 * s);
                                int bw = (int)(26 * s), numW = (int)(34 * s), x = pad + inner;
                                void Stepper(string action, string value, string tip, int stepArg)
                                {
                                    var l = RECT.XYWH(x, y, bw, ctlH); var n2 = RECT.XYWH(x + bw, y, numW, ctlH); var r2 = RECT.XYWH(x + bw + numW, y, bw, ctlH);
                                    glyphs.Add((l, GLeft, 9)); cells.Add((l, action, "-1")); dim.Add(l);
                                    glyphs.Add((r2, GRight, 9)); cells.Add((r2, action, "1")); dim.Add(r2);
                                    texts.Add((n2, value, 14, 700, Center));
                                    var all = new RECT(l.Left, y, r2.Right, y + ctlH);
                                    wheels.Add((all, action, stepArg.ToString())); tips.Add((all, tip + "   ·   " + L.T("Roda do mouse ajusta")));
                                    x = r2.Right;
                                }
                                Stepper("ctl:pickh", nfo.PickWhen.ToString("HH"), L.T("Hora"), 1);
                                var colon = RECT.XYWH(x, y, (int)(10 * s), ctlH); texts.Add((colon, ":", 14, 700, Center)); x = colon.Right;
                                Stepper("ctl:pickm", nfo.PickWhen.ToString("mm"), L.T("Minuto"), 1);
                                int sw = (int)(70 * s);
                                var saveR = new RECT(pad + cw - sw, y + (int)(3 * s), pad + cw, y + ctlH - (int)(3 * s));
                                var clearR = new RECT(saveR.Left - (int)(6 * s) - sw, saveR.Top, saveR.Left - (int)(6 * s), saveR.Bottom);
                                texts.Add((saveR, L.T("Salvar"), 12, 700, Center)); accent.Add(saveR); marks.Add(saveR); cells.Add((saveR, "ctl:picksave", null));
                                texts.Add((clearR, L.T("Sem data"), 12, 400, Center)); chips.Add(clearR); cells.Add((clearR, "ctl:pickclear", null));
                                y += ctlH;
                                var sumR = new RECT(pad + inner, y, pad + cw, y + capH);
                                string sum = nfo.PickWhen.ToString("dddd, d MMMM", ci) + "   ·   " + nfo.PickWhen.ToString("HH:mm", ci);
                                texts.Add((sumR, sum, 11, 400, Left)); dim.Add(sumR);
                                y += capH;
                            }
                        }
                        break;
                    case "note":
                        {
                            // notes in a larger box: wrapped text that scrolls (mouse wheel) when it is taller than the box
                            int textW = cw - inner * 2 - icB, padN = (int)(7 * s);
                            var hs = nfo.NoteItems.Select(t => MeasureWrap(t, textW, (int)(12 * s)) + 2 * padN).ToList();
                            int total = hs.Sum(), view = Math.Min(total, (int)(300 * s));
                            noteMax = Math.Max(0, total - view);
                            int scroll = Compat.Clamp(nfo.NoteScroll, 0, noteMax);
                            var clip = new RECT(pad, y, pad + cw, y + view);
                            scrollArea = clip;
                            int yy = y - scroll;
                            for (int i = 0; i < hs.Count; i++)
                            {
                                if (yy + hs[i] > clip.Top && yy < clip.Bottom)
                                {
                                    wraps.Add((new RECT(pad + inner, yy + padN, pad + inner + textW, yy + hs[i] - padN), nfo.NoteItems[i], clip));
                                    var xr = new RECT(pad + cw - icB, yy, pad + cw - (int)(6 * s), yy + ctlH);
                                    if (xr.Top >= clip.Top && xr.Bottom <= clip.Bottom) { cells.Add((xr, "ctl:notedel", i.ToString())); glyphs.Add((xr, GCancel, 8)); dim.Add(xr); }
                                    // clicking a note opens the editor (only the visible part is clickable)
                                    cells.Add((new RECT(pad, Math.Max(yy, clip.Top), pad + cw - icB, Math.Min(yy + hs[i], clip.Bottom)), "ctl:noteedit", i.ToString()));
                                    int ly = yy + hs[i];
                                    if (i < hs.Count - 1 && ly > clip.Top && ly < clip.Bottom) lines.Add(ly);
                                }
                                yy += hs[i];
                            }
                            if (noteMax > 0)
                            {
                                // thin scrollbar on the right
                                int thumbH = Math.Max((int)(24 * s), view * view / total), bw = Math.Max(2, (int)(3 * s));
                                int ty = clip.Top + (int)((long)scroll * (view - thumbH) / noteMax);
                                thumbs.Add(new RECT(pad + cw - bw, ty, pad + cw, ty + thumbH));
                            }
                            y += view;
                            Item("ctl:noteadd", "", "+  " + L.T("Nova nota"), "", 0);
                        }
                        break;
                }
                if (y == y0 + capH) Item(null, null, "—", "", 0);
                Guide(y0);
            }
            return y;
        }

        static readonly Dictionary<(IntPtr hwnd, int size), (uint[]? img, long at)> iconCache = new();

        /// <summary>
        /// The window's original icon, ready to paint over the panel (color already multiplied by transparency).
        /// The icon is drawn on black and on white: the difference between the two gives the transparency of each pixel.
        /// </summary>
        static unsafe uint[]? IconPixels(IntPtr hwnd, int size)
        {
            if (size <= 0 || size > 128) return null;
            if (iconCache.TryGetValue((hwnd, size), out var hit) && Compat.Tick - hit.at < 15000) return hit.img;
            if (iconCache.Count > 80) iconCache.Clear();
            uint[]? img = null;
            try
            {
                SendMsgTimeout(hwnd, 0x7F /*WM_GETICON*/, new IntPtr(2) /*ICON_SMALL2*/, IntPtr.Zero, 2 /*SMTO_ABORTIFHUNG*/, 40, out IntPtr icon);
                if (icon == IntPtr.Zero) SendMsgTimeout(hwnd, 0x7F, new IntPtr(1) /*ICON_BIG*/, IntPtr.Zero, 2, 40, out icon);
                if (icon == IntPtr.Zero) icon = GetClassLongPtr(hwnd, -34 /*GCLP_HICONSM*/);
                if (icon == IntPtr.Zero) icon = GetClassLongPtr(hwnd, -14 /*GCLP_HICON*/);
                if (icon != IntPtr.Zero)
                {
                    IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
                    var bi = new BITMAPINFO();
                    bi.bmiHeader.biSize = 40; bi.bmiHeader.biWidth = size; bi.bmiHeader.biHeight = -size; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
                    IntPtr bmp = CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
                    if (bmp != IntPtr.Zero)
                    {
                        IntPtr old = SelectObject(mem, bmp);
                        uint* p = (uint*)bits; int n = size * size;
                        var black = new uint[n];
                        for (int i = 0; i < n; i++) p[i] = 0;
                        DrawIconEx(mem, 0, 0, icon, size, size, 0, IntPtr.Zero, 3 /*DI_NORMAL*/); GdiFlush();
                        for (int i = 0; i < n; i++) { black[i] = p[i]; p[i] = 0x00FFFFFF; }
                        DrawIconEx(mem, 0, 0, icon, size, size, 0, IntPtr.Zero, 3); GdiFlush();
                        img = new uint[n];
                        for (int i = 0; i < n; i++)
                        {
                            uint bk = black[i], wh = p[i];
                            int rb = (int)((bk >> 16) & 255), gb = (int)((bk >> 8) & 255), bb = (int)(bk & 255);
                            int diff = ((int)((wh >> 16) & 255) - rb + (int)((wh >> 8) & 255) - gb + (int)(wh & 255) - bb) / 3;
                            int a = Compat.Clamp(255 - diff, 0, 255);
                            if (a == 0) continue;
                            // on black, the color already comes out multiplied by transparency
                            img[i] = ((uint)a << 24) | ((uint)Math.Min(rb, a) << 16) | ((uint)Math.Min(gb, a) << 8) | (uint)Math.Min(bb, a);
                        }
                        SelectObject(mem, old); DeleteObject(bmp);
                    }
                    DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
                }
            }
            catch (Exception e) { Log.Write("icon: " + e.Message); }
            iconCache[(hwnd, size)] = (img, Compat.Tick);
            return img;
        }

        public unsafe void Draw(RECT r, double s, Config c, List<(string keys, string desc)> rows, int cols, int perCol, Info nfo)
        {
            var c1 = Config.Color(c.ActiveBorderStart); var c2 = Config.Color(c.ActiveBorderEnd);
            int b = Math.Max(1, (int)Math.Round(c.BorderSize * s));
            int pad = (int)(PadL * s), rowH = (int)(RowL * s), keyW = (int)(KeyL * s), colW = (int)(ColL * s);
            int cw = Math.Min(r.Width, pad * 2 + colW) - pad * 2;
            var bg = Theme.Bg(0xF2);
            const uint Left = 0x4 | 0x20 | 0x800 | 0x8000, Center = Left | 0x1;
            int top = Build(r.Width, s, nfo);
            int hov = hover >= 0 && hover < cells.Count ? hover : -1;
            RECT hovR = hov >= 0 ? cells[hov].r : default;
            Backdrop();

            Present(r, HWND_TOPMOST, (dc, px, w, h) =>
            {
                SetBkMode(dc, 1); SetTextColor(dc, 0x00FFFFFF);
                foreach (var t in texts)
                {
                    SelectObject(dc, Font((int)(t.size * s), t.weight, "Segoe UI"));
                    var tr = t.r;
                    DrawTextW(dc, t.t, -1, ref tr, t.fmt);
                }
                foreach (var wp in wraps)
                {
                    // clip to the scroll area so the text doesn't spill into the neighbouring rows
                    IntersectClipRect(dc, wp.clip.Left, wp.clip.Top, wp.clip.Right, wp.clip.Bottom);
                    SelectObject(dc, Font((int)(12 * s), 400, "Segoe UI"));
                    var wr = wp.r;
                    DrawTextW(dc, wp.t, -1, ref wr, 0x10 | 0x800 | 0x100); // WORDBREAK | NOPREFIX | NOCLIP (the clip is the area)
                    SelectClipRgn(dc, IntPtr.Zero);
                }
                foreach (var g in glyphs)
                {
                    SelectObject(dc, Font((int)(g.size * s), 400, IcoFont));
                    var gr = g.r;
                    DrawTextW(dc, g.g, -1, ref gr, Center);
                }
                for (int i = 0; i < rows.Count; i++)
                {
                    int col = i / perCol, row = i % perCol, x0 = pad + col * colW, y0 = top + row * rowH;
                    SelectObject(dc, Font((int)(12 * s), 700, "Segoe UI"));
                    var kr = new RECT(x0, y0, x0 + keyW - (int)(8 * s), y0 + rowH);
                    DrawTextW(dc, rows[i].keys, -1, ref kr, Left);
                    SelectObject(dc, Font((int)(12 * s), 400, "Segoe UI"));
                    var dr = new RECT(x0 + keyW, y0, x0 + colW - (int)(10 * s), y0 + rowH);
                    DrawTextW(dc, rows[i].desc, -1, ref dr, Left);
                }
                GdiFlush();
                Compose(px, w, 0, w, 0, Math.Min(h, top), bg, 1.0);
                if (h > top) Compose(px, w, 0, w, top, h, bg, 0.92);
                // dimmed text (date, version, unused items) and items in use in the active border color
                foreach (var d in dim) Tint(px, w, Math.Max(0, d.Left), Math.Min(w, d.Right), Math.Max(0, d.Top), Math.Min(h, d.Bottom), bg, Theme.Dim.r, Theme.Dim.g, Theme.Dim.b);
                foreach (var a in accent) Tint(px, w, Math.Max(0, a.Left), Math.Min(w, a.Right), Math.Max(0, a.Top), Math.Min(h, a.Bottom), bg, c1.r, c1.g, c1.b);
                GlassFinish(px, w, h, s); // after recoloring the text: the sheen must not be taken for letters
                for (int col = 0; col < cols; col++)
                {
                    int x0 = pad + col * colW;
                    if (h > top) Tint(px, w, x0, Math.Min(w, x0 + keyW - (int)(8 * s)), top, h, bg, c1.r, c1.g, c1.b);
                }
                // button backgrounds only show with the mouse over them (cleaner look)
                // no background box on buttons: the chosen one is marked only by the accent color of its text/icon
                if (hov >= 0) Wash(px, w, h, hovR, Theme.Hi, Theme.Hi, Theme.Hi, 0.10);
                foreach (int ly in lines) Wash(px, w, h, new RECT(pad, ly, pad + cw, ly + 1), Theme.Hi, Theme.Hi, Theme.Hi, 0.10);
                foreach (var gd in guides) Wash(px, w, h, gd, c1.r, c1.g, c1.b, 0.45);
                foreach (var tb in thumbs) Wash(px, w, h, tb, Theme.Hi, Theme.Hi, Theme.Hi, 0.35); // thin line next to the open list
                // sliders: dimmed track, filled part with the border gradient and a white knob
                uint white = Theme.FgPremul(1);
                foreach (var sl in sliders)
                {
                    var tk = sl.track;
                    Wash(px, w, h, tk, Theme.Hi, Theme.Hi, Theme.Hi, 0.16);
                    int fx = tk.Left + (int)Math.Round(tk.Width * Compat.Clamp(sl.value, 0, 1));
                    if (sl.off) Wash(px, w, h, new RECT(tk.Left, tk.Top, fx, tk.Bottom), Theme.Hi, Theme.Hi, Theme.Hi, 0.25);
                    else
                        for (int yy = Math.Max(0, tk.Top); yy < Math.Min(h, tk.Bottom); yy++)
                            for (int xx = Math.Max(0, tk.Left); xx < Math.Min(w, fx); xx++)
                                px[yy * w + xx] = Grad(c1, c2, (xx - tk.Left) / (double)Math.Max(1, tk.Width));
                    int kw = Math.Max(3, (int)(3 * s)), kh = (int)(7 * s), cy = (tk.Top + tk.Bottom) / 2;
                    int kx = Compat.Clamp(fx - kw / 2, tk.Left, Math.Max(tk.Left, tk.Right - kw));
                    for (int yy = Math.Max(0, cy - kh); yy < Math.Min(h, cy + kh); yy++)
                        for (int xx = Math.Max(0, kx); xx < Math.Min(w, kx + kw); xx++) px[yy * w + xx] = white;
                }
                foreach (var br in bars) Wash(px, w, h, br.r, Theme.Hi, Theme.Hi, Theme.Hi, br.a);
                foreach (var mt in meters)
                {
                    var tk = mt.track;
                    Wash(px, w, h, tk, Theme.Hi, Theme.Hi, Theme.Hi, 0.16);
                    int fx = tk.Left + (int)Math.Round(tk.Width * Compat.Clamp(mt.value, 0, 1));
                    for (int yy = Math.Max(0, tk.Top); yy < Math.Min(h, tk.Bottom); yy++)
                        for (int xx = Math.Max(0, tk.Left); xx < Math.Min(w, fx); xx++)
                            px[yy * w + xx] = Grad(c1, c2, (xx - tk.Left) / (double)Math.Max(1, tk.Width));
                }
                // pinned apps: the app's icon (a dimmed square while the icon loads)
                foreach (var pd in pinDraw)
                {
                    uint[]? img = AppIcons.Get(pd.pin.Target, pd.pin.IsLink, pd.r.Width);
                    if (img != null) Blit(px, w, h, pd.r.Left, pd.r.Top, img, pd.r.Width, 255);
                    else Wash(px, w, h, pd.r.Shrink(pd.r.Width / 4), Theme.Hi, Theme.Hi, Theme.Hi, 0.25);
                }
                foreach (var tc in trayCells)
                {
                    uint[]? timg = TrayHost.Pixels(tc.ic, tc.icon.Width);
                    if (timg != null) Blit(px, w, h, tc.icon.Left, tc.icon.Top, timg, tc.icon.Width, 255);
                }
                // open apps: the app's original icon (dimmer if the window is on another workspace)
                foreach (var ai in appIcons)
                {
                    int sz = ai.r.Width;
                    uint[]? img = IconPixels(ai.hwnd, sz);
                    if (img == null) { Wash(px, w, h, ai.r.Shrink(sz / 4), Theme.Hi, Theme.Hi, Theme.Hi, ai.faded ? 0.2 : 0.45); continue; }
                    uint k = ai.faded ? 105u : 255u;
                    for (int yy = 0; yy < sz; yy++)
                        for (int xx = 0; xx < sz; xx++)
                        {
                            int X = ai.r.Left + xx, Y = ai.r.Top + yy;
                            if (X < 0 || Y < 0 || X >= w || Y >= h) continue;
                            uint src = img[yy * sz + xx];
                            uint sa = (src >> 24) * k / 255;
                            if (sa == 0) continue;
                            uint sr = ((src >> 16) & 0xFF) * k / 255, sg = ((src >> 8) & 0xFF) * k / 255, sb = (src & 0xFF) * k / 255;
                            uint p = px[Y * w + X], inv = 255 - sa;
                            uint A = Math.Min(255, sa + ((p >> 24) * inv + 127) / 255), R = Math.Min(255, sr + (((p >> 16) & 0xFF) * inv + 127) / 255);
                            uint Gc = Math.Min(255, sg + (((p >> 8) & 0xFF) * inv + 127) / 255), B = Math.Min(255, sb + ((p & 0xFF) * inv + 127) / 255);
                            px[Y * w + X] = (A << 24) | (R << 16) | (Gc << 8) | B;
                        }
                }
                // open app: a discreet dot under the icon
                foreach (var dt in dots)
                {
                    int dw = Math.Max(3, (int)(3 * s)), dx = (dt.Left + dt.Right - dw) / 2;
                    Wash(px, w, h, new RECT(dx, dt.Bottom - (int)(1 * s) - dw, dx + dw, dt.Bottom - (int)(1 * s)), Theme.Hi, Theme.Hi, Theme.Hi, 0.55);
                }
                // active item (workspace, focused app): gradient line, like a group's active tab
                foreach (var un in unders)
                {
                    int ux0 = un.Left + (int)(8 * s), ux1 = un.Right - (int)(8 * s), ut = Math.Max(2, (int)(2 * s));
                    for (int yy = Math.Max(0, un.Bottom - ut); yy < Math.Min(h, un.Bottom); yy++)
                        for (int xx = Math.Max(0, ux0); xx < Math.Min(w, ux1); xx++)
                            px[yy * w + xx] = Grad(c1, c2, (xx - ux0) / (double)Math.Max(1, ux1 - ux0));
                }
            });
        }
    }

    const int PadL = 14, RowL = 24, KeyL = 150, ColL = 400, HeadL = 36, BtnW = 30, BtnH = 28;
    const int WsL = 32, ActL = 34, ChipL = 30, ChipGapL = 5, GapL = 11, SubL = 28, CtlL = 32; // top part of the panel
    static string PosFile => Path.Combine(Config.Dir, "menu.json");

    Config c;
    readonly Button btn;
    readonly Panel panel;
    POINT pos; bool hasPos, open;
    RECT btnRect, panelRect;
    public bool IsOpen => open;
    /// <summary>Right-click on the button: opens MiniWin's menu (the same as the tray icon's).</summary>
    public Action? RightClick;
    /// <summary>Active workspace and which ones have windows (from the WindowManager).</summary>
    public Func<(int active, bool[] used)>? Workspaces;
    /// <summary>Open windows (from the WindowManager), for the app icon row.</summary>
    public Func<List<(IntPtr hwnd, string title, int ws, bool active, bool visible)>>? Windows;
    /// <summary>Click on a panel item: action and argument.</summary>
    public Action<string, string?>? Run;
    List<(string keys, string desc)> rows = new();
    List<(string keys, string desc)> shown = new();
    int pCols = 1, pPer = 1, tickN; double pScale = 1;
    Info info = new();
    string? expanded;
    string? announced;
    bool sessionOpen;
    DateTime calMonth = DateTime.Today;
    int noteScroll;
    /// <summary>To-do getting a date from the calendar, and the date/time picked so far.</summary>
    TodoItem? pickFor; DateTime pickWhen;

    /// <summary>Opens the calendar to set a to-do's date and time (alarm).</summary>
    void PickDue(TodoItem td, DateTime? preset = null)
    {
        var now = DateTime.Now;
        pickFor = td;
        // starts on the requested day (calendar click) or on the date the to-do already has; with no date, on the next full hour
        pickWhen = preset ?? td.DueTime ?? new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);
        calMonth = pickWhen;
        expanded = "cal";
        if (!open) OpenPanel(); else { Gather(); DrawPanel(); }
    }
    readonly Notes notes = Notes.Load();
    // focus timer (Pomodoro): 0 stopped · 1 running · 2 paused · 3 finished
    int focusState; long focusEnds, focusLeft;
    /// <summary>Asks the user for a text (Wi-Fi password) in the launcher box.</summary>
    public Action<string, Action<string>>? Ask;
    /// <summary>Short notice on screen.</summary>
    public Action<string>? Notify;
    /// <summary>Asks for a plain (not hidden) text in the launcher box.</summary>
    public Action<string, Action<string>>? AskText;
    /// <summary>Opens the note editor (title, current text, what to do on save).</summary>
    public Action<string, string, Action<string>>? EditText;
    string launchKeys = "";

    public ShortcutMenu(Config c)
    {
        this.c = c;
        alarm.Dismissed = () => { if (ringing.Count > 0) ringing.Dequeue(); };
        alarm.Snoozed = () =>
        {
            if (ringing.Count == 0) return;
            var t = ringing.Dequeue();
            var later = DateTime.Now.AddMinutes(10);
            t.SetDue(new DateTime(later.Year, later.Month, later.Day, later.Hour, later.Minute, 0));
            notes.Save();
        };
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
        launchKeys = "";
        var lb = c.Bindings.FirstOrDefault(x => x.Action == "launcher");
        if (lb != null) { var (m, k) = Split(lb.Keys); launchKeys = (m.Length > 0 ? m + " + " : "") + Short(k); }
        ClosePanel();
        Show();
    }

    public void Destroy() { btn.Destroy(); panel.Destroy(); tip.Destroy(); alarm.Destroy(); }

    (RECT work, double scale) MonitorAt(POINT p)
    {
        var h = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        GetMonitorInfoW(h, ref mi);
        double s = GetDpiForMonitor(h, 0, out uint dx, out _) == 0 ? dx / 96.0 : 1.0;
        return (mi.rcMonitor, s); // the whole screen: the button can sit in the corner (0,0), over the taskbar
    }

    RECT BtnRect(out double s, out RECT work)
    {
        if (!hasPos)
        {
            // default: the very top-left corner of the main monitor
            var (w0, s0) = MonitorAt(new POINT(0, 0));
            pos = new POINT(w0.Left, w0.Top); hasPos = true; // flush with the corner, no margin
        }
        (work, s) = MonitorAt(pos);
        int w = (int)(BtnW * s), h = (int)(BtnH * s);
        pos = new POINT(Compat.Clamp(pos.X, work.Left, Math.Max(work.Left, work.Right - w)), Compat.Clamp(pos.Y, work.Top, Math.Max(work.Top, work.Bottom - h)));
        return RECT.XYWH(pos.X, pos.Y, w, h);
    }

    /// <summary>Shows (or redraws) the button; also brings it back inside the screen.</summary>
    public void Show()
    {
        if (!c.ShowShortcutMenu) { btn.Hide(); panel.Hide(); open = false; return; }
        var r = BtnRect(out double s, out _);
        btnRect = r;
        btn.Draw(r, s, c, open);
    }

    /// <summary>Keeps the button on top of everything, including the taskbar.</summary>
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
        open = false; Input.WatchClicks = false; sessionOpen = false;
        panel.Hide(); panel.Reset(); expanded = null; pickFor = null; tip.Hide();
        Show();
    }

    /// <summary>A click anywhere outside the button and the list closes the list.</summary>
    public void ClickAt(POINT p) { if (open && !btnRect.Contains(p) && !panelRect.Contains(p)) ClosePanel(); }

    void OpenPanel()
    {
        open = true; Input.WatchClicks = true;
        tickN = 0;
        Sys.RefreshBrightness(); Radios.Refresh();
        Gather();
        Layout();
        DrawPanel();
        Show();
    }

    /// <summary>Reads from Windows what the panel shows. The slower readings only happen every 5 s or with their list open.</summary>
    void Gather()
    {
        var n = new Info();
        var old = info;
        bool slow = tickN++ % 5 == 0;
        try
        {
            var (active, used) = Workspaces?.Invoke() ?? (0, new bool[10]);
            n.WsActive = active; n.WsUsed = used;
            n.Expanded = expanded;
            var allWins = Windows?.Invoke() ?? n.Wins;
            n.Pins = Pins.Items;
            // dock: a pinned app's window gets no icon of its own, it just marks the pinned app as open
            var taken = new HashSet<IntPtr>();
            foreach (var pin in n.Pins)
            {
                var mine = allWins.Where(x => AppMatch.Same(pin, x.hwnd)).ToList();
                foreach (var m in mine) taken.Add(m.hwnd);
                int at = mine.FindIndex(x => x.active);
                // click: if the app is already focused and has more windows, go to the next one
                IntPtr go = mine.Count == 0 ? IntPtr.Zero : mine[(at + 1) % mine.Count].hwnd;
                n.PinWin.Add((go, at >= 0, mine.Count > 0));
            }
            n.Wins = allWins.Where(x => !taken.Contains(x.hwnd)).ToList();
            n.HasVol = Sys.GetVolume(false, out n.Vol, out n.VolMute);
            n.HasMic = Sys.GetVolume(true, out n.Mic, out n.MicMute);
            n.Bright = Sys.Brightness;
            n.Profile = Sys.GetProfile();
            n.Battery = Sys.Battery();
            n.Tray = TrayHost.Icons;
            n.SessionOpen = sessionOpen;
            n.ThemeMode = c.Theme;
            n.NewVersion = c.CheckUpdates ? Updates.Latest : null;
            if (n.Battery == null && expanded == "power") { try { n.Hw = Hardware.Read(); } catch (Exception e) { Log.Write("hardware: " + e.Message); } }
            { try { n.Bat = Power.Read(); } catch (Exception e) { Log.Write("battery: " + e.Message); } }
            if (n.HasVol)
            {
                n.Apps = Sys.Apps();
                if (slow || expanded == "out" || old.OutName.Length == 0)
                {
                    n.Outs = Sys.Outputs();
                    n.OutName = n.Outs.FirstOrDefault(x => x.isDefault).name ?? "";
                }
                else { n.Outs = old.Outs; n.OutName = old.OutName; }
            }
            if (slow || expanded == "disp")
            {
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
                GetMonitorInfoW(MonitorFromPoint(pos, MONITOR_DEFAULTTONEAREST), ref mi);
                n.Disp = Sys.GetDisplay(mi.szDevice);
            }
            else n.Disp = old.Disp;
            n.WifiRadio = Radios.Wifi; n.BtRadio = Radios.Bluetooth;
            if (slow) Radios.Refresh();
            n.HasWifi = Wifi.Ready();
            if (n.HasWifi)
            {
                n.Nets = Wifi.List();
                if (Wifi.FailedNew(n.Nets) != null) Notify?.Invoke(L.T("Não conectou. Confira a senha."));
            }
            n.Net = slow || expanded == "net" ? Sys.Network() : old.Net;
            n.BtDevs = slow || expanded == "bt" ? Radios.Devices() : old.BtDevs;
            if (expanded == "bt" && n.BtRadio != 0) Radios.Scan(); // look for nearby devices (in the background, at most every 15 s)
            n.BtNear = Radios.Nearby; n.BtScanning = Radios.Scanning;
            n.NoteScroll = noteScroll;
            n.Cpu = Sys.Cpu(); n.Mem = Sys.Memory();
            Media.Refresh(); // read in the background; the result shows on the next refresh
            n.MediaHas = Media.Has; n.MediaPlaying = Media.Playing;
            n.MediaText = Media.Artist.Length > 0 && Media.Title.Length > 0 ? Media.Title + "   —   " + Media.Artist : Media.Title;
            n.Kbds = Sys.Keyboards();
            n.FocusState = focusState; n.FocusMinutes = FocusMinutes; n.FocusText = FocusText();
            n.Todos = notes.Todos; n.NoteItems = notes.Items;
            n.CalMonth = calMonth;
            n.PickFor = pickFor; n.PickWhen = pickWhen;
            Weather.Update(c.WeatherCity, c.WeatherFahrenheit); // only fetches if there is a city, and at most every 30 min
            n.WeatherText = Weather.Text; n.WeatherSunny = Weather.Sunny;
            n.WeatherTip = string.IsNullOrWhiteSpace(c.WeatherCity) ? L.T("Clima: clique para escolher a cidade") : Weather.Tip.Length > 0 ? Weather.Tip : L.T("Clima: carregando…");
        }
        catch (Exception e) { Log.Write("panel: " + e.Message); }
        info = n;
    }

    readonly AlarmCard alarm = new();
    readonly Queue<TodoItem> ringing = new();
    int beeps;

    /// <summary>Every second: a to-do whose alarm time has come becomes a card at the top of the screen, with sound, until clicked.</summary>
    void CheckAlarms()
    {
        bool changed = false;
        var now = DateTime.Now;
        foreach (var t in notes.Todos)
            if (!t.Done && t.Alarm && !t.Fired && t.DueTime is DateTime d && d <= now) { t.Fired = true; ringing.Enqueue(t); changed = true; }
        if (changed) notes.Save();
        if (!alarm.Visible && ringing.Count > 0)
        {
            var t = ringing.Peek();
            var (mon, sc) = MonitorAt(pos);
            beeps = 0;
            alarm.Show(mon, sc, c, t.Text, (t.DueTime ?? now).ToString("dddd HH:mm", L.Culture), "OK", "+10 min", "");
        }
        if (alarm.Visible && beeps < 60 && beeps++ % 3 == 0) MessageBeep(0x30); // one beep every 3 s, for up to 1 minute
    }

    int FocusMinutes => c.FocusMinutes is >= 1 and <= 600 ? c.FocusMinutes : 25;

    long FocusRemaining() => focusState == 1 ? Math.Max(0, focusEnds - Compat.Tick) : focusState == 2 ? focusLeft : 0;

    /// <summary>"25 min" when stopped; "18:32" when running or paused.</summary>
    string FocusText()
    {
        if (focusState is 0 or 3) return FocusMinutes + " min";
        long sec = (FocusRemaining() + 999) / 1000;
        return sec / 60 + ":" + (sec % 60).ToString("00");
    }

    void FocusCommand(string arg)
    {
        if (arg == "toggle")
        {
            if (focusState == 1) { focusLeft = FocusRemaining(); focusState = 2; }
            else { focusEnds = Compat.Tick + (focusState == 2 ? focusLeft : FocusMinutes * 60000L); focusState = 1; }
        }
        else if (arg == "reset") focusState = 0;
        else if (int.TryParse(arg, out int m) && m is >= 1 and <= 600)
        {
            c.FocusMinutes = m; c.Save();
            if (focusState is 0 or 3) focusState = 0;
        }
    }

    /// <summary>Panel size and position (changes when a list opens or a control row appears).</summary>
    void Layout()
    {
        var br = BtnRect(out double s, out var work);
        int pad = (int)(PadL * s), rowH = (int)(RowL * s), colW = (int)(ColL * s);
        int top = panel.Measure(pad * 2 + colW, s, info);
        // shortcuts: shown when no list is open and they fit in ONE column; the title shows/hides them with a click.
        // This way the panel never widens by itself or leaves empty space.
        int room = (work.Height - top - pad - (int)(BtnH * s) - 16) / rowH;
        bool forced = expanded == "keys";
        bool show = forced; // the shortcuts start folded; they only show when the title is clicked
        info.KeysShown = show;
        var list = show ? rows : new List<(string keys, string desc)>();
        int maxRows = Math.Max(5, room);
        int cols = forced ? Math.Max(1, (list.Count + maxRows - 1) / maxRows) : 1; // more columns only if the user asked for the list and it does not fit
        while (cols > 1 && pad * 2 + cols * colW > work.Width) cols--;
        int perCol = Math.Max(1, Math.Min(maxRows, (list.Count + cols - 1) / cols));
        shown = list.Take(perCol * cols).ToList();
        int w = pad * 2 + cols * colW, h = top + (shown.Count > 0 ? perCol * rowH + pad : pad / 2);
        int gap = 0; // attached to the button: both read as one piece
        int x = Compat.Clamp(br.Left, work.Left, Math.Max(work.Left, work.Right - w));
        int y = br.Bottom + gap;
        if (y + h > work.Bottom) y = br.Top - gap - h >= work.Top ? br.Top - gap - h : Math.Max(work.Top, work.Bottom - h);
        pCols = cols; pPer = perCol; pScale = s;
        panelRect = RECT.XYWH(x, y, w, Math.Min(h, work.Height));
        Input.WheelRect = panelRect;
    }

    void DrawPanel()
    {
        if (!open) return;
        Layout(); // cheap; the size changes when a list opens, a row appears or the shortcuts fold
        panel.Draw(panelRect, pScale, c, shown, pCols, pPer, info);
    }

    void Activate(string action, string? arg)
    {
        ClosePanel();
        try { Run?.Invoke(action, arg); } catch (Exception e) { Log.Write("panel: " + e); }
    }

    /// <summary>Mouse wheel over a slider: 2% per step, like Windows.</summary>
    public void Wheel(POINT p, int delta)
    {
        if (!open || panel.Dragging) return;
        int x = p.X - panelRect.Left, y = p.Y - panelRect.Top;
        if (panel.SliderAt(x, y, out string id, out double v))
            Slide(id, Compat.Clamp(Math.Round(v * 100 + delta / 120.0 * 2) / 100, 0, 1));
        else if (panel.WheelAt(x, y, out string wa, out string warg))
        {
            int dir = delta > 0 ? 1 : -1;
            if (wa == "ctl:step")
            {
                // volume / microphone / brightness icon: 2% per step
                double cur = warg == "vol" ? info.Vol : warg == "mic" ? info.Mic : info.Bright / 100.0;
                Slide(warg, Compat.Clamp(Math.Round(cur * 100 + dir * 2) / 100, 0, 1));
            }
            else Control(wa, (dir * int.Parse(warg)).ToString());
        }
        else if (panel.ScrollArea.Contains(new POINT(x, y)) && panel.NoteMax > 0)
        {
            // note scrolling
            noteScroll = Compat.Clamp(noteScroll - (int)(delta / 120.0 * 48 * pScale), 0, panel.NoteMax);
            info.NoteScroll = noteScroll;
            DrawPanel();
        }
    }

    readonly Tip tip = new();

    /// <summary>Shows (or hides, with null) the tooltip of the icon under the mouse.</summary>
    void ShowTip(string? text, POINT at)
    {
        if (text == null) tip.Hide(); else tip.Show(at, text, pScale, c);
    }

    /// <summary>Dragging a slider: applies right away and redraws with just the new value.</summary>
    void Slide(string id, double v)
    {
        try
        {
            switch (id)
            {
                case "vol": if (info.VolMute) { Sys.SetMute(false, false); info.VolMute = false; } Sys.SetVolume(false, v); info.Vol = v; break;
                case "mic": if (info.MicMute) { Sys.SetMute(true, false); info.MicMute = false; } Sys.SetVolume(true, v); info.Mic = v; break;
                case "bright": info.Bright = (int)Math.Round(v * 100); Sys.SetBrightness(info.Bright); break;
                default:
                    if (id.StartsWith("app:", StringComparison.Ordinal))
                    {
                        string app = id.Substring(4);
                        Sys.SetAppVolume(app, v);
                        int i = info.Apps.FindIndex(a => a.name == app);
                        if (i >= 0) info.Apps[i] = (app, v, false);
                    }
                    break;
            }
        }
        catch (Exception e) { Log.Write("panel: " + e.Message); }
        DrawPanel();
    }

    /// <summary>Click on a panel setting: applies it and keeps the panel open.</summary>
    void Control(string action, string? arg)
    {
        try
        {
            if (action == "ctl:mute" && arg == "vol") Sys.SetMute(false, !info.VolMute);
            else if (action == "ctl:mute" && arg == "mic") Sys.SetMute(true, !info.MicMute);
            else if (action == "ctl:profile" && int.TryParse(arg, out int p)) Sys.SetProfile(p);
            else if (action == "ctl:keys")
            {
                // shortcuts title: shows/hides the list
                expanded = expanded == "keys" ? null : "keys";
            }
            else if (action == "ctl:cal" && int.TryParse(arg, out int step)) calMonth = new DateTime(calMonth.Year, calMonth.Month, 1).AddMonths(step);
            else if (action == "ctl:calnew" && int.TryParse(arg, out int nd0))
            {
                // click on a calendar day: type the to-do and come back to set the time on that day
                var date = new DateTime(calMonth.Year, calMonth.Month, Math.Min(nd0, DateTime.DaysInMonth(calMonth.Year, calMonth.Month)));
                // today: next full hour; another day: 9:00
                var when = date == DateTime.Today ? date.AddHours(Math.Min(23, DateTime.Now.Hour + 1)) : date.AddHours(9);
                ClosePanel();
                AskText?.Invoke(L.T("Nova tarefa") + "   ·   " + date.ToString("d MMM", L.Culture), text =>
                {
                    var added = notes.AddTodo(text);
                    if (added != null) PickDue(added, when);
                });
                return;
            }
            else if (action == "ctl:calday" && pickFor != null && int.TryParse(arg, out int day))
                pickWhen = new DateTime(calMonth.Year, calMonth.Month, Math.Min(day, DateTime.DaysInMonth(calMonth.Year, calMonth.Month)), pickWhen.Hour, pickWhen.Minute, 0);
            else if (action == "ctl:pickh" && pickFor != null && int.TryParse(arg, out int dh))
                pickWhen = pickWhen.Date.AddHours(((pickWhen.Hour + dh) % 24 + 24) % 24).AddMinutes(pickWhen.Minute);
            else if (action == "ctl:pickm" && pickFor != null && int.TryParse(arg, out int dm))
                pickWhen = pickWhen.Date.AddHours(pickWhen.Hour).AddMinutes((((pickWhen.Minute / 5 * 5) + dm * 5) % 60 + 60) % 60);
            else if ((action == "ctl:picksave" || action == "ctl:pickclear") && pickFor != null)
            {
                // Save: the to-do keeps the date and the alarm on; No date: removes both
                if (action == "ctl:picksave") pickFor.SetDue(pickWhen); else pickFor.SetDue(null);
                notes.Save();
                pickFor = null; expanded = "todo";
            }
            else if (action == "ctl:media") Media.Command(arg ?? "play");
            else if (action == "ctl:kbd" && int.TryParse(arg, out int ki) && ki < info.Kbds.Count) Sys.SetKeyboard(info.Kbds[ki].hkl);
            else if (action == "ctl:focus") FocusCommand(arg ?? "");
            else if (action == "ctl:todo" && int.TryParse(arg, out int ti) && ti < notes.Todos.Count) { notes.Todos[ti].Done = !notes.Todos[ti].Done; notes.Save(); }
            else if (action == "ctl:tododel" && int.TryParse(arg, out int td) && td < notes.Todos.Count) { notes.Todos.RemoveAt(td); notes.Save(); }
            else if (action == "ctl:notedel" && int.TryParse(arg, out int nd) && nd < notes.Items.Count) { notes.Items.RemoveAt(nd); notes.Save(); }
            else if (action == "ctl:todoadd")
            {
                // the to-do is typed in the box in the middle of the screen and kept only in notes.json
                ClosePanel();
                AskText?.Invoke(L.T("Nova tarefa"), text =>
                {
                    var added = notes.AddTodo(text);
                    if (added != null) PickDue(added); // right after the text: the calendar opens to set the date and alarm
                });
                return;
            }
            else if ((action == "ctl:tododue" || action == "ctl:todobell") && int.TryParse(arg, out int di) && di < notes.Todos.Count)
            {
                var item = notes.Todos[di];
                if (action == "ctl:todobell" && item.DueTime != null)
                {
                    // bell: turns the alarm of the set date on/off
                    item.Alarm = !item.Alarm; item.Fired = item.DueTime <= DateTime.Now;
                    notes.Save();
                }
                else { PickDue(item); return; }
            }
            else if (action == "ctl:noteadd" || action == "ctl:noteedit")
            {
                // new note or click on a note: opens the large editor, with Save and Cancel
                int ni = action == "ctl:noteedit" && int.TryParse(arg, out int nx) && nx < notes.Items.Count ? nx : -1;
                string current = ni >= 0 ? notes.Items[ni] : "";
                ClosePanel();
                EditText?.Invoke(L.T(ni >= 0 ? "Nota" : "Nova nota"), current, text => { if (ni >= 0) notes.SetNote(ni, text); else notes.AddNote(text); });
                return;
            }
            else if (action == "ctl:session") sessionOpen = !sessionOpen;
            else if (action == "ctl:theme" && arg is "dark" or "auto" or "pearl" or "frosted" or "liquid")
            {
                c.Theme = arg!;
                c.Save();
                Theme.Apply(arg!);
                Show();
            }
            else if (action == "ctl:expand" && arg == "update")
            {
                // new version: one click downloads, checks and installs; with no published SHA-256, opens the release page
                ClosePanel();
                if (Updates.CanInstall)
                {
                    if (Updates.State != 1) { Updates.Download(); Notify?.Invoke(L.T("Baixando a atualização…")); }
                    return;
                }
                string page = Updates.Page;
                if (page.StartsWith("https://github.com/", StringComparison.Ordinal)) ShellExecuteW(IntPtr.Zero, "open", page, null, null, SW_SHOWNORMAL);
                return;
            }
            else if (action == "ctl:expand")
            {
                if (arg == "cal" && expanded != "cal") calMonth = DateTime.Today;
                pickFor = null; // switching lists drops the date that was being set
                if (arg == "note") noteScroll = 0;
                expanded = expanded == arg ? null : arg; // only one list open at a time
                if (expanded == "net") Wifi.Scan();      // asks Windows for a new scan; the list refreshes by itself
            }
            else if (action == "ctl:out" && int.TryParse(arg, out int oi) && oi < info.Outs.Count) { Sys.SetDefaultOutput(info.Outs[oi].id); info.OutName = ""; }
            else if (action == "ctl:city")
            {
                var cfg = c;
                if (string.IsNullOrWhiteSpace(cfg.WeatherCity))
                {
                    // 1st click: turns the weather on with Windows' location, no typing
                    cfg.WeatherCity = Weather.Auto; cfg.Save();
                }
                else
                {
                    // already on (or the location failed): the box in the middle of the screen changes the city; kept in config.json
                    ClosePanel();
                    AskText?.Invoke(L.T("Cidade do clima (vazio = automático, off = desligar)"), text =>
                    {
                        text = text.Trim();
                        cfg.WeatherCity = text.Length == 0 ? Weather.Auto : text.Equals("off", StringComparison.OrdinalIgnoreCase) ? "" : text.Length > 80 ? text.Substring(0, 80) : text;
                        cfg.Save();
                    });
                    return;
                }
            }
            else if (action == "ctl:btpair" && long.TryParse(arg, out long addr))
            {
                Radios.Pair(addr);
                Notify?.Invoke(L.T("Pareando… confirme na tela do Windows"));
            }
            else if (action == "ctl:radio" && arg == "wifi") Radios.Set(false, info.WifiRadio != 1);
            else if (action == "ctl:radio" && arg == "bt") Radios.Set(true, info.BtRadio != 1);
            else if ((action == "ctl:hz" || action == "ctl:res") && info.Disp != null) { ChangeDisplay(info.Disp, action, arg ?? ""); return; }
            else if (action == "ctl:wifi" && int.TryParse(arg, out int wi) && wi < info.Nets.Count)
            {
                var net = info.Nets[wi];
                if (net.Connected) Wifi.Disconnect();
                else if (Wifi.Unsupported(net)) Notify?.Invoke(L.T("Rede corporativa: conecte pelas Configurações do Windows."));
                else if (Wifi.NeedsPassword(net))
                {
                    // the password is typed in the box in the middle of the screen and goes straight to Windows to store
                    ClosePanel();
                    Ask?.Invoke(L.T("Senha de ") + net.Ssid, pw => { if (!Wifi.Connect(net, pw)) Notify?.Invoke(L.T("Não conectou. Confira a senha.")); });
                    return;
                }
                else if (!Wifi.Connect(net, null)) Notify?.Invoke(L.T("Não conectou. Confira a senha."));
            }
        }
        catch (Exception e) { Log.Write("panel: " + e.Message); }
        Gather();
        DrawPanel();
    }

    /// <summary>Changes the refresh rate or resolution and asks whether to keep it; with no answer in 12 s it reverts (like Windows does).</summary>
    void ChangeDisplay(Sys.Display d, string action, string arg)
    {
        int w = d.W, h = d.H, hz = d.Hz;
        if (action == "ctl:hz") { if (!int.TryParse(arg, out hz)) return; }
        else
        {
            var parts = arg.Split('x');
            if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h)) return;
            // keeps the current rate if the new resolution supports it; otherwise its highest one
            if (d.Modes.TryGetValue((w, h), out var rates) && rates.Count > 0 && !rates.Contains(hz)) hz = rates.Max();
        }
        if (w == d.W && h == d.H && hz == d.Hz) return;
        ClosePanel();
        if (!Sys.SetDisplay(d.Device, w, h, hz, false)) return;
        int answer = MessageBoxTimeoutW(IntPtr.Zero, L.T("Manter esta configuração de tela? Ela volta sozinha em 12 segundos."), "MiniWin", 0x4 | 0x20 | 0x100 | 0x10000 | 0x40000, 0, 12000);
        if (answer == 6) Sys.SetDisplay(d.Device, w, h, hz, true);
        else Sys.SetDisplay(d.Device, d.W, d.H, d.Hz, false);
    }

    /// <summary>About once a second: keeps the button on top and, with the panel open, refreshes the clock, workspaces and controls.</summary>
    public void Tick()
    {
        Raise();
        try
        {
            if (Updates.State == 2 && Updates.Ready is string setup)
            {
                Updates.State = 0;
                Notify?.Invoke(L.T("Instalando a atualização…"));
                Run?.Invoke("update-install", setup);
            }
            else if (Updates.State == -1)
            {
                Updates.State = 0;
                Notify?.Invoke(L.T("Não foi possível baixar a atualização"));
                string page = Updates.Page;
                if (page.StartsWith("https://github.com/", StringComparison.Ordinal)) ShellExecuteW(IntPtr.Zero, "open", page, null, null, SW_SHOWNORMAL);
            }
            Updates.Check(c.CheckUpdates);
            if (c.CheckUpdates && Updates.Latest is string nv && announced != nv)
            {
                announced = nv; // notify once per version
                Notify?.Invoke(L.T("Nova versão do MiniWin") + ": v" + nv);
            }
        }
        catch (Exception e) { Log.Write("update: " + e.Message); }
        try { TrayHost.Tick(); } catch (Exception e) { Log.Write("tray: " + e.Message); }
        try { Power.Sample(); } catch (Exception e) { Log.Write("battery: " + e.Message); }
        try { CheckAlarms(); } catch (Exception e) { Log.Write("alarm: " + e.Message); }
        if (focusState == 1 && Compat.Tick >= focusEnds)
        {
            // the focus timer notifies even with the panel closed
            focusState = 3;
            Notify?.Invoke(L.T("Foco concluído!"));
        }
        if (!open || panel.Dragging) return;
        GetCursorPos(out var p);
        if (!panelRect.Contains(p)) { panel.ResetHover(); tip.Hide(); } // the mouse left the panel: remove the highlight and the tooltip
        Gather();
        DrawPanel();
    }

    // ---------- short list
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

    /// <summary>Only the shortcuts marked "Menu"; keys of the same action (W A S D, 1…5) become one row.</summary>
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
