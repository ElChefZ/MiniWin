using System;
using System.Collections.Generic;
using System.Linq;

namespace MiniWin;

public enum LayoutKind { Dwindle, Scrolling, Master, Floating }
public enum FsMode { None, Fullscreen, Maximized, TiledFullscreen }

public static class Model
{
    public static LayoutKind? ParseLayout(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "dwindle" => LayoutKind.Dwindle,
        "scrolling" => LayoutKind.Scrolling,
        "master" => LayoutKind.Master,
        "floating" => LayoutKind.Floating,
        _ => null,
    };

    public static string Name(LayoutKind k) => k.ToString().ToLowerInvariant();

    public static Dir? ParseDir(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "l" or "left" => Dir.Left,
        "r" or "right" => Dir.Right,
        "u" or "up" => Dir.Up,
        "d" or "down" => Dir.Down,
        _ => null,
    };
}

public sealed class MWindow
{
    public readonly IntPtr Hwnd;
    public string Class = "", Process = "";
    public Workspace? Ws;
    public Tile? Tile;                 // null = floating / special / minimized
    public List<MWindow>? Special;     // scratchpad or Quake console
    public bool Floating, FloatedByMode, Popped, PopWasFloat, Pseudo, Minimized, WasFloat;
    public int PseudoW, PseudoH;
    public RECT FloatRect; public bool HasFloatRect;
    public FsMode Fs;
    public bool HiddenByUs;
    public long LastOpTick;            // ignores SHOW/HIDE events caused by us
    public int Ml = 7, Mt = 0, Mr = 7, Mb = 7; // invisible DWM margins (cache)
    public int MaxW, MaxH;             // maximum size declared by the app (0 = no limit)
    public int MinW, MinH;             // minimum size the app accepts (visible area)
    public bool NoMini;                // the app won't let itself be kept off screen
    public bool Mini;                  // shown as a thumbnail; the real window is off screen
    public RECT MiniRect;
    public int LearnW, LearnH;         // how many times the minimum was learned in practice
    public RECT Seen;                  // real size at the last check
    public int Miss;                   // checks in a row in which it was out of place
    public RECT Placed;                // last visible rectangle requested
    public long LastUse;               // when it last got focus
    public MWindow(IntPtr h) { Hwnd = h; }
    public override string ToString() => $"{Process}:{Class}";
}

/// <summary>A layout "tile": one window, or a group (tabs) of windows.</summary>
public sealed class Tile
{
    public readonly List<MWindow> Members = new();
    public int Active;
    public bool IsGroup;
    public RECT Rect;
    public bool Visible = true;
    public double ColumnWidth = -1;    // scrolling layout
    public int MinW = 1, MinH = 1;     // minimum of the tile (window + border + gap)
    public MWindow Current => Members[Compat.Clamp(Active, 0, Members.Count - 1)];
}

public sealed class Workspace
{
    public int Index;
    public Monitor Mon;
    public LayoutKind Layout;
    public readonly List<Tile> Tiles = new();
    public DNode? Root;
    public readonly Dictionary<Tile, DNode> Leaves = new();
    public readonly List<MWindow> Floating = new();
    public readonly List<MWindow> Minimized = new();
    public readonly List<MWindow> Mru = new();
    public MWindow? Focused;
    public double MasterRatio = 0.5;
    public int ScrollX;
    public int PromoteNext;            // next small window to enter the big area (Win+Tab)

    public Workspace(Monitor m, int i, LayoutKind l) { Mon = m; Index = i; Layout = l; }
    public IEnumerable<MWindow> Tiled => Tiles.SelectMany(t => t.Members);
    public IEnumerable<MWindow> All => Tiled.Concat(Floating);
    public bool IsEmpty => Tiles.Count == 0 && Floating.Count == 0;
    public bool IsVisible => Mon.Current == this;
    public bool Contains(MWindow w) => w.Ws == this && !w.Minimized;

    public void Touch(MWindow w) { Mru.Remove(w); Mru.Add(w); Focused = w; w.LastUse = Compat.Tick; }
    public MWindow? Fallback()
    {
        for (int i = Mru.Count - 1; i >= 0; i--) if (Contains(Mru[i]) && (Mru[i].Tile == null || Mru[i].Tile!.Current == Mru[i])) return Mru[i];
        return Tiles.FirstOrDefault()?.Current ?? Floating.LastOrDefault();
    }
}

public sealed class Monitor
{
    public IntPtr HMon;
    public string Device = "";
    public RECT Bounds, Work;
    public double Scale = 1;
    public readonly Workspace[] Ws = new Workspace[10];
    public int Active, Previous;
    public Workspace Current => Ws[Active];
    public int Px(double v) => (int)Math.Round(v * Scale);
}
