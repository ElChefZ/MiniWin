using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using static MiniWin.N;

// security: the Windows DLLs the app uses are only loaded from the system folder (System32), never from the
// program's folder or the current folder, where someone could plant a fake DLL with the same name
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace MiniWin;

public static class Program
{
    public const string Version = "0.23";
    static WindowManager wm = null!;
    static Tray tray = null!;
    static ShortcutMenu? menu;
    static Launcher? launcher;
    static NoteEditor? editor;
    static int raiseTick;
    static IntPtr hwnd;
    static WndProc? wndProc;
    static WinEventProc? evProc;
    static readonly IntPtr[] evHooks = new IntPtr[3];
    static uint taskbarCreated;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [STAThread]
    public static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2
        // Opening a new version replaces the one running: asks the old one to exit
        // (it gives back the windows and the taskbar) and waits for it to finish.
        using var mutex = new Mutex(false, "MiniWin.SingleInstance");
        bool got;
        try { got = mutex.WaitOne(0); } catch (AbandonedMutexException) { got = true; }
        // MiniWin.exe --exit: closes the running instance properly (used by the uninstaller/installer)
        bool exitOnly = Array.Exists(args, a => a.Equals("--exit", StringComparison.OrdinalIgnoreCase));
        if (exitOnly)
        {
            if (!got)
            {
                IntPtr run = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "MiniWinMain", null);
                if (run != IntPtr.Zero) PostThreadMessageW(GetWindowThreadProcessId(run, out _), 0x0012 /*WM_QUIT*/, IntPtr.Zero, IntPtr.Zero);
                try { got = mutex.WaitOne(8000); } catch (AbandonedMutexException) { got = true; }
            }
            if (got) try { mutex.ReleaseMutex(); } catch { }
            return 0;
        }
        if (!got)
        {
            IntPtr old = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "MiniWinMain", null);
            if (old != IntPtr.Zero)
            {
                uint tid = GetWindowThreadProcessId(old, out _);
                PostThreadMessageW(tid, 0x0012 /*WM_QUIT*/, IntPtr.Zero, IntPtr.Zero);
            }
            try { got = mutex.WaitOne(5000); } catch (AbandonedMutexException) { got = true; }
            if (!got)
            {
                // the old one didn't answer: force it closed (hidden windows are recovered on start)
                int me = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcesses())
                    try { if (p.Id != me && p.ProcessName.StartsWith("MiniWin", StringComparison.OrdinalIgnoreCase)) p.Kill(); } catch { }
                try { got = mutex.WaitOne(4000); } catch (AbandonedMutexException) { got = true; }
            }
        }
        if (!got) { MessageBoxW(IntPtr.Zero, L.T("Outra versão do MiniWin está rodando e não fechou. Feche-a pelo Gerenciador de Tarefas e abra esta de novo."), "MiniWin", 0x30); return 0; }

        var cfg = Config.Load();
        L.Init(cfg.Language);
        MiniWin.Theme.Apply(cfg.Theme);
        FixAutostart();

        wndProc = WndProcImpl;
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(wndProc),
            hInstance = GetModuleHandleW(null),
            lpszClassName = "MiniWinMain",
        };
        RegisterClassExW(ref wc);
        hwnd = CreateWindowExW(WS_EX_TOOLWINDOW_U, "MiniWinMain", "MiniWin", WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

        wm = new WindowManager(cfg, hwnd);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log.Write("FATAL " + e.ExceptionObject); try { wm.Shutdown(); } catch { } };

        try { wm.Start(); }
        catch (Exception e) { Log.Write("start: " + e); }

        Input.Install(wm, hwnd, cfg);
        evProc = OnWinEvent;
        evHooks[0] = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, evProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        evHooks[1] = SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, evProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        evHooks[2] = SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, IntPtr.Zero, evProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

        tray = new Tray(hwnd);
        tray.Add();
        wm.TipChanged += t => tray.SetTip(t);
        wm.UpdateTip();
        wm.Announce("MiniWin " + Version);

        try { menu = new ShortcutMenu(cfg); menu.RightClick = Menu; menu.Workspaces = wm.WorkspaceState; menu.Windows = wm.OpenWindows; menu.Run = PanelAction;
            menu.Notify = t => wm.Announce(t);
            menu.Ask = (title, done) => launcher?.Ask(wm.C, title, done);
            menu.AskText = (title, done) => launcher?.Ask(wm.C, title, done, false, 0);
            menu.EditText = (title, text, done) => { editor ??= new NoteEditor(); editor.Open(wm.C, title, text, done); }; wm.Reloaded += () => menu.Update(wm.C); }
        catch (Exception e) { Log.Write("menu: " + e); }
        if (cfg.TrayIcons) TrayHost.Start();
        Radios.Refresh();
        Weather.Update(cfg.WeatherCity, cfg.WeatherFahrenheit); // only does something if the user has already picked a city
        Sys.RefreshBrightness(); // reads the brightness right at start (only exists on laptops)
        try { launcher = new Launcher(); }
        catch (Exception e) { Log.Write("launcher: " + e); }

        while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }

        foreach (var h in evHooks) if (h != IntPtr.Zero) UnhookWinEvent(h);
        Input.Uninstall();
        menu?.Destroy();
        launcher?.Destroy();
        editor?.Destroy();
        wm.Shutdown();
        tray.Remove();
        try { mutex.ReleaseMutex(); } catch { }
        return 0;
    }

    static void OnWinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
    {
        try { wm.OnWinEvent(ev, h, obj, child); }
        catch (Exception e) { Log.Write("event: " + e); }
    }

    static IntPtr WndProcImpl(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            switch (m)
            {
                case Input.WM_APP_CMD:
                    {
                        int i = w.ToInt32();
                        var b = Input.Bindings;
                        if (i >= 0 && i < b.Count)
                        {
                            if (b[i].Action == "pause") { wm.TogglePause(); wm.UpdateTip(); }
                            else if (b[i].Action == "launcher") { if (!wm.Paused) { menu?.ClosePanel(); launcher?.Toggle(wm.C); } }
                            else if (!wm.Paused) wm.Execute(b[i]);
                        }
                        return IntPtr.Zero;
                    }
                case Input.WM_APP_CLICK:
                    menu?.ClickAt(new POINT(w.ToInt32(), l.ToInt32()));
                    launcher?.ClickAt(new POINT(w.ToInt32(), l.ToInt32()));
                    wm.OnClick(new POINT(w.ToInt32(), l.ToInt32()));
                    return IntPtr.Zero;
                case Input.WM_APP_WHEEL:
                    {
                        long v = l.ToInt64();
                        menu?.Wheel(new POINT((int)(v & 0xFFFFFFFF), (int)(v >> 32)), w.ToInt32());
                        return IntPtr.Zero;
                    }
                case Input.WM_APP_DRAGEND:
                    wm.DragEnd(new POINT(w.ToInt32(), l.ToInt32()));
                    return IntPtr.Zero;
                case 0x0218: // WM_POWERBROADCAST: the screen turned on/off (for the battery history)
                    Power.OnBroadcast(w, l);
                    return new IntPtr(1);
                case WM_TIMER:
                    wm.OnTimer(w.ToInt32());
                    if (w.ToInt32() == WindowManager.TimerTick && ++raiseTick % 16 == 0) menu?.Tick();
                    return IntPtr.Zero;
                case WM_CLOSE:
                case 0x0016: // WM_ENDSESSION: logoff/shutdown gives back the taskbar and the windows
                    if (m == WM_CLOSE || w != IntPtr.Zero) PostQuitMessage(0);
                    return IntPtr.Zero;
                case WM_DISPLAYCHANGE:
                    wm.OnDisplayChange();
                    menu?.Show();
                    return IntPtr.Zero;
                case WM_SETTINGCHANGE:
                    if (w.ToInt32() == 0x2F) wm.OnDisplayChange(); // SPI_SETWORKAREA (the taskbar changed)
                    break;
                case Tray.WM_APP_TRAY:
                    {
                        uint ev = (uint)(l.ToInt64() & 0xFFFF);
                        if (ev == WM_RBUTTONUP || ev == WM_LBUTTONUP) Menu();
                        return IntPtr.Zero;
                    }
            }
            if (m == taskbarCreated && taskbarCreated != 0) tray.Add();
        }
        catch (Exception e) { Log.Write("wndproc: " + e); }
        return DefWindowProcW(h, m, w, l);
    }

    static void Menu()
    {
        string lang = (wm.C.Language ?? "auto").ToLowerInvariant();
        if (Array.IndexOf(L.Codes, lang) < 0) lang = "auto";
        int id = tray.ShowMenu(wm.Paused, wm.ActiveLayout, Autostart, lang);
        switch (id)
        {
            case Tray.IdPause: wm.TogglePause(); wm.UpdateTip(); break;
            case Tray.IdReload: wm.Reload(); break;
            case Tray.IdConfig: WindowManager.Exec($"\"{Notepad}\" \"{Config.FilePath}\""); break;
            case Tray.IdKeys: ShowKeys(); break;
            case Tray.IdAutostart: Autostart = !Autostart; break;
            case Tray.IdExit: PostQuitMessage(0); break;
            default:
                if (id >= Tray.IdLayout && id < Tray.IdLayout + 4) wm.SetActiveLayout((LayoutKind)(id - Tray.IdLayout));
                else if (id >= Tray.IdLanguage && id < Tray.IdLanguage + L.Codes.Length) wm.SetLanguage(L.Codes[id - Tray.IdLanguage]);
                break;
        }
    }

    /// <summary>Clicks in the button panel (workspaces, launcher, power, updates).</summary>
    static void PanelAction(string action, string? arg)
    {
        switch (action)
        {
            case "launcher": if (!wm.Paused) launcher?.Toggle(wm.C); break;
            case "pin":
                if (!wm.Paused && int.TryParse(arg, out int pi) && pi >= 0 && pi < Pins.Items.Count) Launcher.Start(Pins.Items[pi].Target, Pins.Items[pi].IsLink);
                break;
            case "win": if (!wm.Paused && long.TryParse(arg, out long hw)) wm.ActivateWindow(new IntPtr(hw)); break;
            case "update-install":
                {
                    // only runs the installer MiniWin itself downloaded and checked (its own temp folder, expected name)
                    string dir = Path.Combine(Path.GetTempPath(), "MiniWin-update");
                    if (arg == null || !File.Exists(arg) || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(arg)), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                        || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(arg), @"^MiniWin-Setup-[0-9.]+\.exe$")) break;
                    try
                    {
                        // /S = no screens; the installer waits for MiniWin to close, swaps the program and opens the new version
                        Process.Start(new ProcessStartInfo(arg, "/S") { UseShellExecute = false, WorkingDirectory = dir });
                        PostQuitMessage(0); // closes properly: gives back the windows and the taskbar
                    }
                    catch (Exception e) { Log.Write("update: " + e.Message); }
                    break;
                }
            case "lock": LockWorkStation(); break;
            case "sleep": ThreadPool.QueueUserWorkItem(_ => { try { SetSuspendState(0, 0, 0); } catch (Exception e) { Log.Write("sleep: " + e.Message); } }); break;
            case "restart":
            case "shutdown":
                {
                    // always asks first: a wrong click must not shut down the PC
                    string q = L.T(action == "restart" ? "Reiniciar o computador agora?" : "Desligar o computador agora?");
                    if (MessageBoxW(IntPtr.Zero, q, "MiniWin", 0x4 | 0x30 | 0x100 | 0x10000 | 0x40000) != 6) break; // YESNO, default "No"
                    ShellExecuteW(IntPtr.Zero, "open", Path.Combine(Environment.SystemDirectory, "shutdown.exe"), action == "restart" ? "/r /t 0" : "/s /t 0", null, SW_HIDE);
                    break;
                }
            default: if (!wm.Paused) wm.Execute(new BindingCfg("", "", action, arg)); break;
        }
    }

    static void ShowKeys()
    {
        var path = Path.Combine(Config.Dir, "atalhos.txt");
        var lines = Input.Bindings.Select(b => $"{b.Keys,-32} {L.T(b.Desc)}");
        File.WriteAllText(path, L.T("MiniWin — atalhos (edite em config.json)") + "\r\n\r\n" + string.Join("\r\n", lines));
        WindowManager.Exec($"\"{Notepad}\" \"{path}\"");
    }

    /// <summary>Full path of Notepad (avoids resolving "notepad.exe" through PATH).</summary>
    static string Notepad => Path.Combine(Environment.SystemDirectory, "notepad.exe");

#pragma warning disable CA1416
    static bool Autostart
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("MiniWin") != null;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("MiniWin", $"\"{Process.GetCurrentProcess().MainModule?.FileName}\"");
            else k.DeleteValue("MiniWin", false);
        }
    }

    /// <summary>
    /// "Start with Windows" points to the exe that turned the option on. If that exe is an older version (or no longer
    /// exists), it now points to this one; so after a restart the newest version always opens.
    /// </summary>
    static void FixAutostart()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k?.GetValue("MiniWin") is not string cmd) return;
            string me = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            if (me.Length == 0) return;
            string target = cmd.Trim().Trim('"');
            if (string.Equals(target, me, StringComparison.OrdinalIgnoreCase)) return;
            bool older = true;
            if (File.Exists(target))
            {
                var theirs = FileVersionInfo.GetVersionInfo(target);
                var ours = FileVersionInfo.GetVersionInfo(me);
                older = new Version(theirs.FileMajorPart, theirs.FileMinorPart, theirs.FileBuildPart) < new Version(ours.FileMajorPart, ours.FileMinorPart, ours.FileBuildPart);
            }
            if (!older) return;
            k.SetValue("MiniWin", $"\"{me}\"");
            Log.Write("start with Windows: now opens " + me + " (was " + target + ")");
        }
        catch (Exception e) { Log.Write("start with Windows: " + e.Message); }
    }
#pragma warning restore CA1416
}
