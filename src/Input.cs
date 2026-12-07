using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

[Flags] public enum Mods { None = 0, Win = 1, Shift = 2, Ctrl = 4, Alt = 8 }

/// <summary>Global shortcuts through low-level hooks (lets combinations with the Windows key be captured).</summary>
public static class Input
{
    public const int WheelDown = 0x10000, WheelUp = 0x10001;
    public const uint WM_APP_CMD = WM_APP + 1, WM_APP_DRAGEND = WM_APP + 2, WM_APP_CLICK = WM_APP + 3, WM_APP_WHEEL = WM_APP + 4;
    /// <summary>On while the shortcut list is open: reports every click on the screen.</summary>
    public static volatile bool WatchClicks;
    /// <summary>Area of the open panel: the mouse wheel over it adjusts the sliders (volume etc.) instead of scrolling the window behind.</summary>
    public static RECT WheelRect;
    const byte VK_MASK = 0xE8; // unassigned key: stops the Start menu from opening when Win is released

    static IntPtr kbHook, msHook, msgWnd;
    static HookProc? kbProc, msProc;
    static readonly Dictionary<(Mods, int), int> map = new();
    static readonly HashSet<int> swallowUp = new();
    static List<BindingCfg> bindings = new();
    static WindowManager wm = null!;
    static bool dragging;

    public static IReadOnlyList<BindingCfg> Bindings => bindings;

    public static void Install(WindowManager w, IntPtr msg, Config c)
    {
        wm = w; msgWnd = msg;
        Rebuild(c);
        kbProc = KbProc; msProc = MsProc;
        IntPtr mod = GetModuleHandleW(null);
        kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbProc, mod, 0);
        msHook = SetWindowsHookEx(WH_MOUSE_LL, msProc, mod, 0);
    }

    public static void Uninstall()
    {
        if (kbHook != IntPtr.Zero) UnhookWindowsHookEx(kbHook);
        if (msHook != IntPtr.Zero) UnhookWindowsHookEx(msHook);
        kbHook = msHook = IntPtr.Zero;
    }

    public static void Rebuild(Config c)
    {
        map.Clear();
        bindings = c.Bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            if (!TryParse(bindings[i].Keys, out var m, out var k)) { Log.Write("invalid shortcut: " + bindings[i].Keys); continue; }
            map[(m, k)] = i;
        }
    }

    public static bool TryParse(string s, out Mods mods, out int key)
    {
        mods = Mods.None; key = -1;
        foreach (var raw in s.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = raw.Trim().ToUpperInvariant();
            switch (p)
            {
                case "SUPER": case "WIN": case "META": mods |= Mods.Win; break;
                case "SHIFT": mods |= Mods.Shift; break;
                case "CTRL": case "CONTROL": mods |= Mods.Ctrl; break;
                case "ALT": mods |= Mods.Alt; break;
                default: key = KeyCode(p); break;
            }
        }
        return key >= 0;
    }

    static int KeyCode(string k)
    {
        if (k.Length == 1 && ((k[0] >= 'A' && k[0] <= 'Z') || (k[0] >= '0' && k[0] <= '9'))) return k[0];
        if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k.Substring(1), out var f) && f is >= 1 and <= 24) return 0x70 + f - 1;
        return k switch
        {
            "LEFT" => 0x25, "UP" => 0x26, "RIGHT" => 0x27, "DOWN" => 0x28,
            "TAB" => 0x09, "HOME" => 0x24, "END" => 0x23, "PAGEUP" => 0x21, "PAGEDOWN" => 0x22,
            "RETURN" or "ENTER" => 0x0D, "SPACE" => 0x20, "ESC" or "ESCAPE" => 0x1B, "BACKSPACE" => 0x08,
            "DELETE" => 0x2E, "INSERT" => 0x2D,
            "MINUS" => 0xBD, "EQUAL" or "PLUS" => 0xBB, "GRAVE" or "QUOTE" => 0xC0, "SLASH" => 0xBF, "ABNT_SLASH" => 0xC1,
            "BACKSLASH" => 0xDC, "COMMA" => 0xBC, "PERIOD" => 0xBE, "SEMICOLON" => 0xBA, "APOSTROPHE" => 0xDE,
            "LBRACKET" => 0xDB, "RBRACKET" => 0xDD, "NUMPAD_MINUS" => 0x6D, "NUMPAD_PLUS" => 0x6B,
            "WHEEL_DOWN" or "MOUSE_DOWN" => WheelDown, "WHEEL_UP" or "MOUSE_UP" => WheelUp,
            _ => -1,
        };
    }

    static Mods Current()
    {
        var m = Mods.None;
        if (KeyDown(0x5B) || KeyDown(0x5C)) m |= Mods.Win;
        if (KeyDown(0x10)) m |= Mods.Shift;
        if (KeyDown(0x11)) m |= Mods.Ctrl;
        if (KeyDown(0x12)) m |= Mods.Alt;
        return m;
    }

    static bool IsModifier(int vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5);

    static void Mask()
    {
        keybd_event(VK_MASK, 0, 0, UIntPtr.Zero);
        keybd_event(VK_MASK, 0, 2, UIntPtr.Zero);
    }

    static unsafe IntPtr KbProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && !wm.Paused)
        {
            var k = (KBDLLHOOKSTRUCT*)lParam;
            bool injected = (k->flags & 0x10) != 0;
            int vk = (int)k->vkCode;
            uint msg = (uint)wParam;
            if (!injected)
            {
                if ((msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN) && !IsModifier(vk))
                {
                    var mods = Current();
                    if (mods != Mods.None && map.TryGetValue((mods, vk), out int idx))
                    {
                        if ((mods & (Mods.Win | Mods.Alt)) != 0) Mask();
                        swallowUp.Add(vk);
                        PostMessageW(msgWnd, WM_APP_CMD, new IntPtr(idx), IntPtr.Zero);
                        return new IntPtr(1);
                    }
                }
                else if ((msg == WM_KEYUP || msg == WM_SYSKEYUP) && swallowUp.Remove(vk)) return new IntPtr(1);
            }
        }
        return CallNextHookEx(kbHook, code, wParam, lParam);
    }

    static unsafe IntPtr MsProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && ((uint)wParam == WM_LBUTTONDOWN || (uint)wParam == WM_RBUTTONDOWN))
        {
            var c = (MSLLHOOKSTRUCT*)lParam;
            PostMessageW(msgWnd, WM_APP_CLICK, new IntPtr(c->pt.X), new IntPtr(c->pt.Y));
        }
        if (code >= 0 && (uint)wParam == WM_MOUSEWHEEL && WatchClicks)
        {
            var c = (MSLLHOOKSTRUCT*)lParam;
            if ((c->flags & 1) == 0 && WheelRect.Contains(c->pt))
            {
                short delta = (short)(c->mouseData >> 16);
                PostMessageW(msgWnd, WM_APP_WHEEL, new IntPtr(delta), new IntPtr(((long)(uint)c->pt.Y << 32) | (uint)c->pt.X));
                return new IntPtr(1);
            }
        }
        if (code >= 0 && !wm.Paused)
        {
            var m = (MSLLHOOKSTRUCT*)lParam;
            if ((m->flags & 1) == 0) // not injected
            {
                uint msg = (uint)wParam;
                switch (msg)
                {
                    case WM_MOUSEWHEEL:
                        {
                            var mods = Current();
                            if (mods == Mods.None) break;
                            short delta = (short)(m->mouseData >> 16);
                            if (map.TryGetValue((mods, delta < 0 ? WheelDown : WheelUp), out int idx))
                            {
                                if ((mods & (Mods.Win | Mods.Alt)) != 0) Mask();
                                PostMessageW(msgWnd, WM_APP_CMD, new IntPtr(idx), IntPtr.Zero);
                                return new IntPtr(1);
                            }
                            break;
                        }
                    case WM_LBUTTONDOWN:
                    case WM_RBUTTONDOWN:
                        if ((Current() & Mods.Win) != 0 && wm.DragBegin(m->pt, msg == WM_RBUTTONDOWN))
                        {
                            Mask(); dragging = true;
                            return new IntPtr(1);
                        }
                        break;
                    case WM_MOUSEMOVE:
                        if (dragging) wm.DragMove(m->pt);
                        break;
                    case WM_LBUTTONUP:
                    case WM_RBUTTONUP:
                        if (dragging)
                        {
                            dragging = false;
                            PostMessageW(msgWnd, WM_APP_DRAGEND, new IntPtr(m->pt.X), new IntPtr(m->pt.Y));
                            return new IntPtr(1);
                        }
                        break;
                }
            }
        }
        return CallNextHookEx(msHook, code, wParam, lParam);
    }
}
