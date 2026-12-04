using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using static MiniWin.N;

namespace MiniWin;

public static class Program
{
    public const string Version = "0.22";
    static WindowManager wm = null!;
    static Tray tray = null!;
    static ShortcutMenu? menu;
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
        // Abrir uma versão nova substitui a que estiver rodando: pede para a antiga sair
        // (ela devolve as janelas e a barra de tarefas) e espera ela terminar.
        using var mutex = new Mutex(false, "MiniWin.SingleInstance");
        bool got;
        try { got = mutex.WaitOne(0); } catch (AbandonedMutexException) { got = true; }
        // MiniWin.exe --exit: fecha a instância aberta do jeito certo (usado pelo desinstalador/instalador)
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
                // a antiga não respondeu: encerra à força (as janelas escondidas são recuperadas ao iniciar)
                int me = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcesses())
                    try { if (p.Id != me && p.ProcessName.StartsWith("MiniWin", StringComparison.OrdinalIgnoreCase)) p.Kill(); } catch { }
                try { got = mutex.WaitOne(4000); } catch (AbandonedMutexException) { got = true; }
            }
        }
        if (!got) { MessageBoxW(IntPtr.Zero, L.T("Outra versão do MiniWin está rodando e não fechou. Feche-a pelo Gerenciador de Tarefas e abra esta de novo."), "MiniWin", 0x30); return 0; }

        var cfg = Config.Load();
        L.Init(cfg.Language);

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

        try { menu = new ShortcutMenu(cfg); menu.RightClick = Menu; wm.Reloaded += () => menu.Update(wm.C); }
        catch (Exception e) { Log.Write("menu: " + e); }

        while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }

        foreach (var h in evHooks) if (h != IntPtr.Zero) UnhookWinEvent(h);
        Input.Uninstall();
        menu?.Destroy();
        wm.Shutdown();
        tray.Remove();
        try { mutex.ReleaseMutex(); } catch { }
        return 0;
    }

    static void OnWinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
    {
        try { wm.OnWinEvent(ev, h, obj, child); }
        catch (Exception e) { Log.Write("evento: " + e); }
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
                            else if (!wm.Paused) wm.Execute(b[i]);
                        }
                        return IntPtr.Zero;
                    }
                case Input.WM_APP_CLICK:
                    menu?.ClickAt(new POINT(w.ToInt32(), l.ToInt32()));
                    wm.OnClick(new POINT(w.ToInt32(), l.ToInt32()));
                    return IntPtr.Zero;
                case Input.WM_APP_DRAGEND:
                    wm.DragEnd(new POINT(w.ToInt32(), l.ToInt32()));
                    return IntPtr.Zero;
                case WM_TIMER:
                    wm.OnTimer(w.ToInt32());
                    if (w.ToInt32() == WindowManager.TimerTick && ++raiseTick % 16 == 0) menu?.Raise();
                    return IntPtr.Zero;
                case WM_CLOSE:
                case 0x0016: // WM_ENDSESSION: logoff/desligar devolve a barra de tarefas e as janelas
                    if (m == WM_CLOSE || w != IntPtr.Zero) PostQuitMessage(0);
                    return IntPtr.Zero;
                case WM_DISPLAYCHANGE:
                    wm.OnDisplayChange();
                    menu?.Show();
                    return IntPtr.Zero;
                case WM_SETTINGCHANGE:
                    if (w.ToInt32() == 0x2F) wm.OnDisplayChange(); // SPI_SETWORKAREA (barra de tarefas mudou)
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

    static void ShowKeys()
    {
        var path = Path.Combine(Config.Dir, "atalhos.txt");
        var lines = Input.Bindings.Select(b => $"{b.Keys,-32} {L.T(b.Desc)}");
        File.WriteAllText(path, L.T("MiniWin — atalhos (edite em config.json)") + "\r\n\r\n" + string.Join("\r\n", lines));
        WindowManager.Exec($"\"{Notepad}\" \"{path}\"");
    }

    /// <summary>Caminho completo do Bloco de Notas (evita resolver "notepad.exe" pelo PATH).</summary>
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
#pragma warning restore CA1416
}
