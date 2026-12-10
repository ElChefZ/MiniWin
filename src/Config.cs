using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MiniWin;

public sealed class BindingCfg
{
    public string Keys { get; set; } = "";
    public string Action { get; set; } = "";
    public string? Arg { get; set; }
    public string Desc { get; set; } = "";
    /// <summary>Text in the on-screen shortcut menu. Empty = doesn't show in the menu.</summary>
    public string? Menu { get; set; }
    public BindingCfg() { }
    public BindingCfg(string keys, string desc, string action, string? arg = null, string? menu = null) { Keys = keys; Desc = desc; Action = action; Arg = arg; Menu = menu; }
}

/// <summary>Defaults mirror Omarchy 4.5's default/hypr/looknfeel.lua.</summary>
public sealed class Config
{
    public const int CurrentVersion = 7;
    /// <summary>Interface language: "auto" (Windows' own), "en", "pt" or "es".</summary>
    public string Language { get; set; } = "auto";
    public int ConfigVersion { get; set; }
    public int GapsIn { get; set; } = 0;   // no space between windows
    public int GapsOut { get; set; } = 0;
    public int BorderSize { get; set; } = 2;
    /// <summary>Seconds the active window border stays visible after switching (0 = always visible).</summary>
    public int BorderSeconds { get; set; } = 10;
    public string ActiveBorderStart { get; set; } = "rgba(33ccffee)";
    public string ActiveBorderEnd { get; set; } = "rgba(00ff99ee)";
    public string InactiveBorder { get; set; } = "rgba(595959aa)";
    public int Rounding { get; set; } = 0;
    public string DefaultLayout { get; set; } = "dwindle";
    public double ColumnWidth { get; set; } = 0.49;
    public double MasterRatio { get; set; } = 0.5;
    public bool NewIsMaster { get; set; } = true;
    public bool WarpCursor { get; set; } = true;
    public bool FocusOnActivate { get; set; } = true;
    public bool HideSpecialOnWorkspaceChange { get; set; } = true;
    /// <summary>Uses the whole screen and hides the Windows taskbar (like F11 in a browser).</summary>
    public bool FullArea { get; set; } = true;
    /// <summary>false = fixed pattern: slots never change size because of the app in them.</summary>
    public bool RespectMinSize { get; set; } = false;
    /// <summary>Obsolete: MiniWin no longer hides the dock; use the dock's own visibility mode.</summary>
    public bool HideDockOnClick { get; set; } = false; // no effect since 0.17 (see WindowManager.HideDock)
    /// <summary>Process name of the dock (without .exe).</summary>
    public List<string> DockProcesses { get; set; } = new() { "NovaTaskbar", "CleanWinVista" };
    /// <summary>Weather city in the panel. Empty (default) = weather off and no internet connection.</summary>
    public string WeatherCity { get; set; } = "";
    /// <summary>true = temperature in °F.</summary>
    public bool WeatherFahrenheit { get; set; } = false;
    /// <summary>Length of the panel's focus timer, in minutes.</summary>
    public int FocusMinutes { get; set; } = 25;
    public bool ShowOsd { get; set; } = true;
    public bool ShowShortcutMenu { get; set; } = true;
    public int GroupbarHeight { get; set; } = 22;
    public int GroupbarFontSize { get; set; } = 12;
    public string GroupbarFont { get; set; } = "Consolas";
    /// <summary>Shows the Windows tray icons (the mini apps next to the clock) in the panel.</summary>
    public bool TrayIcons { get; set; } = true;
    /// <summary>Once a day asks GitHub whether there's a new version (offers a one-click update; nothing happens without a click).</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Panel look: "liquid" (default), "pearl", "frosted", "dark" or "auto" (follows Windows).</summary>
    public string Theme { get; set; } = "liquid";
    public string QconsoleCommand { get; set; } = "wt.exe -w new";
    public double QconsoleHeight { get; set; } = 0.5;

    public List<string> IgnoreClasses { get; set; } = new()
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "Windows.UI.Core.CoreWindow",
        "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "NotifyIconOverflowWindow",
        "MultitaskingViewFrame", "ForegroundStaging", "SysShadow", "tooltips_class32",
    };
    public List<string> IgnoreProcesses { get; set; } = new()
    {
        "Taskmgr", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp", "LockApp",
        "TextInputHost", "PowerToys.PowerLauncher", "ScreenClippingHost", "SnippingTool",
    };
    /// <summary>Regexes matched against class, process or title: windows that start floating.</summary>
    public List<string> FloatRules { get; set; } = new()
    {
        "^#32770$", "^OperationStatusWindow$", "^(Calculator|Calculadora)$", "Picture-in-Picture|Picture in picture",
    };

    public List<BindingCfg> Bindings { get; set; } = DefaultBindings();

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniWin");
    public static string FilePath => Path.Combine(Dir, "config.json");

    public static Config Load()
    {
        Directory.CreateDirectory(Dir);
        if (File.Exists(FilePath))
        {
            try
            {
                var c = Json.Read<Config>(File.ReadAllText(FilePath));
                if (c != null)
                {
                    if (c.Bindings == null || c.Bindings.Count == 0) c.Bindings = DefaultBindings();
                    if (c.ConfigVersion == 2)
                    {
                        // v3: just adds the full-area shortcut
                        if (!c.Bindings.Any(x => x.Action == "toggle_full_area"))
                        {
                            int at = c.Bindings.FindIndex(x => x.Action == "fullscreen");
                            c.Bindings.Insert(at < 0 ? c.Bindings.Count : at + 1, FullAreaBinding());
                        }
                        c.ConfigVersion = 3;
                        try { File.WriteAllText(FilePath, Json.Write(c, true)); } catch { }
                    }
                    if (c.ConfigVersion == 3)
                    {
                        // v4: minimal space between windows (only changes it if still on the old 5/10 default)
                        if (c.GapsIn == 5 && c.GapsOut == 10) { c.GapsIn = 1; c.GapsOut = 1; }
                        c.ConfigVersion = 4;
                        try { File.WriteAllText(FilePath, Json.Write(c, true)); } catch { }
                    }
                    if (c.ConfigVersion == 4)
                    {
                        // v5: no space between windows (only changes it if still on the 1/1 or 5/10 default)
                        if ((c.GapsIn == 1 && c.GapsOut == 1) || (c.GapsIn == 5 && c.GapsOut == 10)) { c.GapsIn = 0; c.GapsOut = 0; }
                        c.ConfigVersion = 5;
                        try { File.WriteAllText(FilePath, Json.Write(c, true)); } catch { }
                    }
                    if (c.ConfigVersion == 5)
                    {
                        // v6: just adds the launcher shortcut (if the key is still free)
                        var lb = LauncherBinding();
                        if (!c.Bindings.Any(x => x.Action == "launcher") && !c.Bindings.Any(x => SameKeys(x.Keys, lb.Keys)))
                        {
                            int at = c.Bindings.FindLastIndex(x => x.Action == "promote");
                            c.Bindings.Insert(at + 1, lb);
                        }
                        c.ConfigVersion = 6;
                        try { File.WriteAllText(FilePath, Json.Write(c, true)); } catch { }
                    }
                    if (c.ConfigVersion == 6)
                    {
                        // v7: windows edge to edge, no space at all (can be increased again later)
                        c.GapsIn = 0; c.GapsOut = 0;
                        c.ConfigVersion = CurrentVersion;
                        try { File.WriteAllText(FilePath, Json.Write(c, true)); } catch { }
                    }
                    if (c.ConfigVersion < CurrentVersion)
                    {
                        // shortcuts reorganised for the left hand: replaces the old ones and keeps a copy
                        try { File.Copy(FilePath, Path.Combine(Dir, "config.antigo.json"), true); } catch { }
                        c.Bindings = DefaultBindings();
                        if (Math.Abs(c.MasterRatio - 0.55) < 0.001) c.MasterRatio = 0.5;
                        c.ConfigVersion = CurrentVersion;
                        try { File.WriteAllText(FilePath, Json.Write(c, true)); } catch { }
                    }
                    return c;
                }
            }
            catch (Exception e)
            {
                Log.Write("invalid config: " + e.Message);
                N.MessageBoxW(IntPtr.Zero, L.T("config.json inválido, usando padrão.") + "\n\n" + e.Message, "MiniWin", 0x30);
                return new Config();
            }
        }
        var d = new Config { ConfigVersion = CurrentVersion };
        File.WriteAllText(FilePath, Json.Write(d, true));
        return d;
    }

    public void Save() { try { File.WriteAllText(FilePath, Json.Write(this, true)); } catch { } }

    static BindingCfg FullAreaBinding() => new("SUPER + SHIFT + F", "Liga/desliga a área total (esconde a barra de tarefas)", "toggle_full_area", null, "Área total (como F11)");

    static BindingCfg LauncherBinding() => new("SUPER + SPACE", "Launcher: digite o nome do app e Enter", "launcher", null, "Abrir um app (launcher)");
    static bool SameKeys(string a, string b) => Input.TryParse(a, out var ma, out var ka) && Input.TryParse(b, out var mb, out var kb) && ma == mb && ka == kb;

    [System.Web.Script.Serialization.ScriptIgnore]
    public LayoutKind DefaultLayoutKind => Model.ParseLayout(DefaultLayout) ?? LayoutKind.Dwindle;

    /// <summary>"rgba(RRGGBBAA)" / "rgb(RRGGBB)" / "#RRGGBB[AA]" → (r,g,b,a)</summary>
    public static (byte r, byte g, byte b, byte a) Color(string s)
    {
        s = s.Trim().ToLowerInvariant().Replace("rgba(", "").Replace("rgb(", "").Replace(")", "").Replace("#", "");
        if (s.Length == 6) s += "ff";
        if (s.Length != 8 || !uint.TryParse(s, NumberStyles.HexNumber, null, out uint v)) return (0x33, 0xcc, 0xff, 0xee);
        return ((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// <summary>
    /// Shortcuts designed for the left hand only: thumb on the Windows key and fingers on
    /// Tab, Q W A S D, Z X C, F G T and 1–5. The actions are the same as Omarchy's bindings/tiling.lua.
    /// </summary>
    public static List<BindingCfg> DefaultBindings()
    {
        var b = new List<BindingCfg>
        {
            new("SUPER + TAB", "Alternar: traz a próxima janela para a área grande", "promote", null, "Trazer janela para a área grande"),
            new("SUPER + SHIFT + TAB", "Alternar no sentido contrário", "promote", "back"),
            LauncherBinding(),
        };
        string[] keys = { "W", "A", "S", "D" }, arrows = { "UP", "LEFT", "DOWN", "RIGHT" }, dirs = { "u", "l", "d", "r" };
        string[] names = { "acima", "à esquerda", "abaixo", "à direita" };
        for (int i = 0; i < 4; i++) b.Add(new($"SUPER + {keys[i]}", $"Focar janela {names[i]}", "focus", dirs[i], "Focar outra janela"));
        for (int i = 0; i < 4; i++) b.Add(new($"SUPER + SHIFT + {keys[i]}", $"Trocar com a janela {names[i]}", "swap", dirs[i], "Mover janela de lugar"));
        string[] rs = { "0,-100", "-100,0", "0,100", "100,0" };
        for (int i = 0; i < 4; i++) b.Add(new($"SUPER + CTRL + {keys[i]}", "Redimensionar janela", "resize", rs[i], "Redimensionar janela"));
        b.AddRange(new BindingCfg[]
        {
            new("SUPER + Q", "Fechar janela", "close", null, "Fechar janela"),
            new("SUPER + F", "Tela cheia", "fullscreen", null, "Tela cheia"),
            FullAreaBinding(),
            new("SUPER + T", "Alternar flutuante/lado a lado", "toggle_float", null, "Soltar / encaixar janela"),
            new("SUPER + Z", "Inverter a divisão (lado a lado / em cima)", "toggle_split", null, "Inverter a divisão"),
            new("SUPER + X", "Próximo layout do workspace", "cycle_layout", null, "Trocar o layout"),
            new("SUPER + G", "Agrupar/desagrupar (abas)", "group_toggle", null, "Agrupar em abas"),
        });
        for (int i = 1; i <= 5; i++) b.Add(new($"SUPER + {i}", $"Ir ao workspace {i}", "workspace", i.ToString(), "Ir ao workspace"));
        for (int i = 1; i <= 5; i++) b.Add(new($"SUPER + SHIFT + {i}", $"Mover janela ao workspace {i}", "move_to_workspace", i.ToString(), "Levar janela ao workspace"));
        b.AddRange(new BindingCfg[]
        {
            new("SUPER + C", "Mostrar/ocultar scratchpad", "scratchpad", null, "Gaveta (scratchpad)"),
            new("SUPER + GRAVE", "Console Quake", "qconsole", null, "Terminal suspenso"),

            // ---- not in the menu: less used
            new("SUPER + SHIFT + C", "Mover janela ao scratchpad", "move_to_scratchpad"),
            new("SUPER + SHIFT + GRAVE", "Mover janela ao console Quake", "move_to_qconsole"),
            new("SUPER + ALT + X", "Layout anterior do workspace", "cycle_layout", "back"),
            new("SUPER + ALT + F", "Largura total (maximizado)", "maximize"),
            new("SUPER + CTRL + F", "Tela cheia no bloco", "tiled_fullscreen"),
            new("SUPER + B", "Destacar janela (flutua e fixa no topo)", "pop"),
            new("SUPER + SHIFT + Z", "Minimizar janela", "minimize"),
            new("SUPER + ALT + Z", "Janela pseudo", "pseudo"),
            new("SUPER + RETURN", "Terminal", "exec", "wt.exe"),
            new("SUPER + CTRL + ALT + Q", "Fechar todas as janelas", "close_all"),
            new("SUPER + CTRL + TAB", "Último workspace usado", "workspace_former"),
            new("SUPER + WHEEL_DOWN", "Próximo workspace", "workspace_next"),
            new("SUPER + WHEEL_UP", "Workspace anterior", "workspace_prev"),
            new("SUPER + ALT + G", "Tirar janela do grupo", "group_out"),
            new("SUPER + ALT + TAB", "Próxima aba do grupo", "group_next"),
            new("SUPER + ALT + SHIFT + TAB", "Aba anterior do grupo", "group_prev"),
            new("CTRL + ALT + TAB", "Focar próximo monitor", "focus_monitor", "+1"),
        });
        for (int i = 0; i < 4; i++)
        {
            b.Add(new($"SUPER + {arrows[i]}", $"Focar janela {names[i]}", "focus", dirs[i]));
            b.Add(new($"SUPER + SHIFT + {arrows[i]}", $"Trocar com a janela {names[i]}", "swap", dirs[i]));
            b.Add(new($"SUPER + ALT + {keys[i]}", $"Mover janela ao grupo {names[i]}", "move_into_group", dirs[i]));
            b.Add(new($"SUPER + CTRL + SHIFT + {keys[i]}", $"Mover janela ao monitor {names[i]}", "move_window_to_monitor", dirs[i]));
            b.Add(new($"SUPER + SHIFT + ALT + {keys[i]}", $"Mover workspace ao monitor {names[i]}", "move_workspace_to_monitor", dirs[i]));
        }
        for (int i = 6; i <= 10; i++)
        {
            string k = (i % 10).ToString();
            b.Add(new($"SUPER + {k}", $"Ir ao workspace {i}", "workspace", i.ToString()));
            b.Add(new($"SUPER + SHIFT + {k}", $"Mover janela ao workspace {i}", "move_to_workspace", i.ToString()));
        }
        for (int i = 1; i <= 10; i++) b.Add(new($"SUPER + SHIFT + ALT + {i % 10}", $"Mover janela ao workspace {i} (sem seguir)", "move_to_workspace_silent", i.ToString()));
        return b;
    }
}

public static class Log
{
    public static void Write(string s)
    {
        try
        {
            var p = Path.Combine(Config.Dir, "log.txt");
            var fi = new FileInfo(p);
            if (fi.Exists && fi.Length > 1024 * 1024)
            {
                // keeps only the last 1 MB; if the copy fails (log.old.txt locked), the log is cut anyway so it never keeps growing
                try { File.Copy(p, Path.Combine(Config.Dir, "log.old.txt"), true); } catch { }
                File.Delete(p);
            }
            File.AppendAllText(p, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}\n");
        }
        catch { }
    }
}
