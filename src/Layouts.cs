using System;
using System.Collections.Generic;
using System.Linq;

namespace MiniWin;

/// <summary>Node of the dwindle layout binary tree (Hyprland).</summary>
public sealed class DNode
{
    public DNode? Parent, A, B;
    public Tile? Leaf;
    public bool Vertical;      // true = A on the left / B on the right
    public bool Manual;        // direction chosen by the user (do not recompute)
    public double Ratio = 0.5;
    public RECT Rect;
}

/// <summary>
/// Omarchy's three tiling layouts: dwindle (default), scrolling (columns, niri style)
/// and master. The Tiles list and the dwindle tree are always kept in sync, so switching
/// layouts keeps the order.
/// </summary>
public static class Layouts
{
    // ---------- structure ----------
    public static void Insert(Workspace ws, Tile tile, Tile? after, bool atFront)
    {
        int idx = atFront ? 0 : after != null && ws.Tiles.Contains(after) ? ws.Tiles.IndexOf(after) + 1 : ws.Tiles.Count;
        ws.Tiles.Insert(idx, tile);

        var leaf = new DNode { Leaf = tile };
        ws.Leaves[tile] = leaf;
        if (ws.Root == null) { ws.Root = leaf; return; }
        tile.Rect = default;

        DNode target = after != null && ws.Leaves.TryGetValue(after, out var t) ? t : LastLeaf(ws.Root);
        var r = target.Rect;
        // dwindle: splits along the longer side; force_split = 2 → the new window goes right/bottom;
        // preserve_split = true → the direction is stored in the node.
        var split = new DNode { Vertical = r.IsEmpty || r.Width >= r.Height, Rect = r };
        Replace(ws, target, split);
        split.A = target; split.B = leaf; target.Parent = split; leaf.Parent = split;
        if (!r.IsEmpty) LayoutNode(split, r);
    }

    public static void Remove(Workspace ws, Tile tile)
    {
        ws.Tiles.Remove(tile);
        if (!ws.Leaves.Remove(tile, out var node)) return;
        var p = node.Parent;
        if (p == null) { ws.Root = null; return; }
        var sib = p.A == node ? p.B! : p.A!;
        Replace(ws, p, sib);
    }

    /// <summary>Docks the tile next to <paramref name="target"/>, on the given side (drop while dragging).</summary>
    public static void InsertSide(Workspace ws, Tile tile, Tile target, Dir side)
    {
        bool first = side is Dir.Left or Dir.Up;
        int idx = ws.Tiles.IndexOf(target);
        ws.Tiles.Insert(first ? idx : idx + 1, tile);
        var leaf = new DNode { Leaf = tile };
        ws.Leaves[tile] = leaf;
        var t = ws.Leaves[target];
        var split = new DNode { Vertical = side is Dir.Left or Dir.Right, Manual = true, Rect = t.Rect };
        Replace(ws, t, split);
        split.A = first ? leaf : t; split.B = first ? t : leaf;
        t.Parent = split; leaf.Parent = split;
    }

    // ---------- minimum sizes
    static int MinW(DNode n) => n.Leaf != null ? n.Leaf.MinW : n.Vertical ? MinW(n.A!) + MinW(n.B!) : Math.Max(MinW(n.A!), MinW(n.B!));
    static int MinH(DNode n) => n.Leaf != null ? n.Leaf.MinH : n.Vertical ? Math.Max(MinH(n.A!), MinH(n.B!)) : MinH(n.A!) + MinH(n.B!);

    /// <summary>Size of the first part respecting the minimums; if it doesn't fit, splits in proportion to the minimums.</summary>
    static int Fit(int want, int minA, int minB, int total)
    {
        if (minA + minB <= total) return Compat.Clamp(want, minA, total - minB);
        return (int)((long)total * minA / Math.Max(1, minA + minB));
    }

    /// <summary>Splits <paramref name="total"/> into equal parts, giving more to whoever has a larger minimum.</summary>
    static int[] Distribute(int total, int[] mins)
    {
        int n = mins.Length; var size = new int[n];
        long sum = 0; foreach (var m in mins) sum += m;
        if (sum >= total)
        {
            int acc = 0;
            for (int i = 0; i < n; i++) { size[i] = i == n - 1 ? total - acc : (int)((long)total * mins[i] / Math.Max(1, sum)); acc += size[i]; }
            return size;
        }
        var locked = new bool[n]; int rest = total, free = n;
        for (bool again = true; again && free > 0;)
        {
            again = false;
            int share = rest / free;
            for (int i = 0; i < n; i++)
                if (!locked[i] && mins[i] > share) { locked[i] = true; size[i] = mins[i]; rest -= mins[i]; free--; again = true; }
        }
        int k = 0, used = 0;
        for (int i = 0; i < n; i++)
            if (!locked[i]) { k++; size[i] = k == free ? rest - used : rest / free; used += size[i]; }
        return size;
    }

    static void Replace(Workspace ws, DNode old, DNode nw)
    {
        var p = old.Parent;
        nw.Parent = p;
        if (p == null) ws.Root = nw;
        else if (p.A == old) p.A = nw;
        else p.B = nw;
    }

    static void Freeze(DNode? n) { if (n == null || n.Leaf != null) return; n.Manual = true; Freeze(n.A); Freeze(n.B); }

    static DNode LastLeaf(DNode n) { while (n.Leaf == null) n = n.B!; return n; }

    public static void Swap(Workspace ws, Tile a, Tile b)
    {
        int ia = ws.Tiles.IndexOf(a), ib = ws.Tiles.IndexOf(b);
        if (ia < 0 || ib < 0) return;
        ws.Tiles[ia] = b; ws.Tiles[ib] = a;
        var na = ws.Leaves[a]; var nb = ws.Leaves[b];
        na.Leaf = b; nb.Leaf = a; ws.Leaves[a] = nb; ws.Leaves[b] = na;
        (a.ColumnWidth, b.ColumnWidth) = (b.ColumnWidth, a.ColumnWidth);
    }

    public static void ToggleSplit(Workspace ws, Tile t)
    {
        if (ws.Leaves.TryGetValue(t, out var n) && n.Parent != null) { n.Parent.Vertical = !n.Parent.Vertical; n.Parent.Manual = true; }
    }

    // ---------- geometry ----------
    public static void Arrange(Workspace ws, RECT area, Config c)
    {
        foreach (var t in ws.Tiles) t.Visible = true;
        int n = ws.Tiles.Count;
        if (n == 0) return;
        switch (ws.Layout)
        {
            case LayoutKind.Dwindle:
                if (ws.Root != null) LayoutNode(ws.Root, area);
                break;

            case LayoutKind.Master:
                if (n == 1) { ws.Tiles[0].Rect = area; break; }
                int stackMin = 1;
                for (int i = 1; i < n; i++) stackMin = Math.Max(stackMin, ws.Tiles[i].MinW);
                int mw = Fit((int)(area.Width * ws.MasterRatio), ws.Tiles[0].MinW, stackMin, area.Width);
                ws.Tiles[0].Rect = new RECT(area.Left, area.Top, area.Left + mw, area.Bottom);
                var hs = Distribute(area.Height, ws.Tiles.Skip(1).Select(t => t.MinH).ToArray());
                int y = area.Top;
                for (int i = 1; i < n; i++)
                {
                    ws.Tiles[i].Rect = new RECT(area.Left + mw, y, area.Right, y + hs[i - 1]);
                    y += hs[i - 1];
                }
                break;

            case LayoutKind.Scrolling:
                if (n == 1) { ws.Tiles[0].Rect = area; ws.ScrollX = 0; break; }
                int W = area.Width, x = 0;
                var xs = new int[n]; var wd = new int[n];
                for (int i = 0; i < n; i++)
                {
                    double f = ws.Tiles[i].ColumnWidth > 0 ? ws.Tiles[i].ColumnWidth : c.ColumnWidth;
                    wd[i] = Math.Min(W, Math.Max(Math.Max(50, ws.Tiles[i].MinW), (int)(W * f))); xs[i] = x; x += wd[i];
                }
                int fi = ws.Focused?.Tile != null ? ws.Tiles.IndexOf(ws.Focused.Tile) : -1;
                if (fi >= 0)
                {
                    if (xs[fi] < ws.ScrollX) ws.ScrollX = xs[fi];
                    if (xs[fi] + wd[fi] > ws.ScrollX + W) ws.ScrollX = xs[fi] + wd[fi] - W;
                }
                ws.ScrollX = Compat.Clamp(ws.ScrollX, 0, Math.Max(0, x - W));
                for (int i = 0; i < n; i++)
                {
                    var t = ws.Tiles[i];
                    t.Rect = new RECT(area.Left + xs[i] - ws.ScrollX, area.Top, area.Left + xs[i] - ws.ScrollX + wd[i], area.Bottom);
                    t.Visible = xs[i] >= ws.ScrollX - 2 && xs[i] + wd[i] <= ws.ScrollX + W + 2;
                }
                break;
        }
    }

    static void LayoutNode(DNode n, RECT r)
    {
        n.Rect = r;
        if (n.Leaf != null) { n.Leaf.Rect = r; return; }
        // Default: always splits along the longer side of the space. So with 3 windows one gets
        // half the screen and the other two share the other half equally.
        if (!n.Manual) n.Vertical = r.Width >= r.Height;
        if (n.Vertical)
        {
            int w = Fit((int)Math.Round(r.Width * n.Ratio), MinW(n.A!), MinW(n.B!), r.Width);
            LayoutNode(n.A!, new RECT(r.Left, r.Top, r.Left + w, r.Bottom));
            LayoutNode(n.B!, new RECT(r.Left + w, r.Top, r.Right, r.Bottom));
        }
        else
        {
            int h = Fit((int)Math.Round(r.Height * n.Ratio), MinH(n.A!), MinH(n.B!), r.Height);
            LayoutNode(n.A!, new RECT(r.Left, r.Top, r.Right, r.Top + h));
            LayoutNode(n.B!, new RECT(r.Left, r.Top + h, r.Right, r.Bottom));
        }
    }

    public static Tile? Neighbor(Workspace ws, Tile t, Dir d)
    {
        if (ws.Layout == LayoutKind.Scrolling)
        {
            int i = ws.Tiles.IndexOf(t);
            if (d == Dir.Left && i > 0) return ws.Tiles[i - 1];
            if (d == Dir.Right && i >= 0 && i < ws.Tiles.Count - 1) return ws.Tiles[i + 1];
            return null;
        }
        return Geo(t.Rect, ws.Tiles.Where(o => o != t && o.Visible).Select(o => (o, o.Rect)), d);
    }

    /// <summary>Picks the closest candidate in the direction, preferring those that overlap on the perpendicular axis.</summary>
    public static T? Geo<T>(RECT c, IEnumerable<(T item, RECT r)> cands, Dir d) where T : class
    {
        T? best = null; long bestScore = long.MaxValue;
        foreach (var (it, r) in cands)
        {
            long primary, overlap, perp;
            switch (d)
            {
                case Dir.Left:
                    if (r.Center.X >= c.Center.X || r.Left >= c.Left) continue;
                    primary = c.Left - r.Right; overlap = Overlap(c.Top, c.Bottom, r.Top, r.Bottom); perp = Math.Abs(r.Center.Y - c.Center.Y); break;
                case Dir.Right:
                    if (r.Center.X <= c.Center.X || r.Right <= c.Right) continue;
                    primary = r.Left - c.Right; overlap = Overlap(c.Top, c.Bottom, r.Top, r.Bottom); perp = Math.Abs(r.Center.Y - c.Center.Y); break;
                case Dir.Up:
                    if (r.Center.Y >= c.Center.Y || r.Top >= c.Top) continue;
                    primary = c.Top - r.Bottom; overlap = Overlap(c.Left, c.Right, r.Left, r.Right); perp = Math.Abs(r.Center.X - c.Center.X); break;
                default:
                    if (r.Center.Y <= c.Center.Y || r.Bottom <= c.Bottom) continue;
                    primary = r.Top - c.Bottom; overlap = Overlap(c.Left, c.Right, r.Left, r.Right); perp = Math.Abs(r.Center.X - c.Center.X); break;
            }
            long score = (overlap > 0 ? 0 : 10_000_000) + Math.Abs(primary) * 1000 + perp;
            if (score < bestScore) { bestScore = score; best = it; }
        }
        return best;
    }

    static long Overlap(int a1, int a2, int b1, int b2) => Math.Max(0, Math.Min(a2, b2) - Math.Max(a1, b1));

    /// <summary>Moves edge <paramref name="edge"/> of the tile by <paramref name="delta"/> px (positive = right/down).</summary>
    public static bool ResizeEdge(Workspace ws, Tile t, Dir edge, int delta, RECT area, Config c)
    {
        if (delta == 0) return true;
        bool horiz = edge is Dir.Left or Dir.Right;
        switch (ws.Layout)
        {
            case LayoutKind.Dwindle:
                if (!ws.Leaves.TryGetValue(t, out var node)) return false;
                for (var ch = node; ch.Parent != null; ch = ch.Parent)
                {
                    var p = ch.Parent;
                    if (p.Vertical != horiz) continue;
                    bool inA = p.A == ch;
                    if (((edge is Dir.Right or Dir.Down) && inA) || ((edge is Dir.Left or Dir.Up) && !inA))
                    {
                        double size = horiz ? p.Rect.Width : p.Rect.Height;
                        if (size <= 0) return false;
                        // part of the real split on screen (may differ from Ratio because of the minimums)
                        double cur = (horiz ? p.A!.Rect.Width : p.A!.Rect.Height) / size;
                        p.Ratio = Compat.Clamp(cur + delta / size, 0.1, 0.9);
                        Freeze(ws.Root); // after a manual resize, the current directions stay fixed
                        return true;
                    }
                }
                return false;

            case LayoutKind.Master:
                if (!horiz || ws.Tiles.Count < 2 || area.Width <= 0) return false;
                bool isMaster = ws.Tiles[0] == t;
                if ((isMaster && edge == Dir.Right) || (!isMaster && edge == Dir.Left))
                {
                    ws.MasterRatio = Compat.Clamp(ws.MasterRatio + delta / (double)area.Width, 0.1, 0.9);
                    return true;
                }
                return false;

            case LayoutKind.Scrolling:
                if (!horiz || area.Width <= 0) return false;
                double cw = t.ColumnWidth > 0 ? t.ColumnWidth : c.ColumnWidth;
                t.ColumnWidth = Compat.Clamp(cw + (edge == Dir.Right ? delta : -delta) / (double)area.Width, 0.1, 1.0);
                return true;
        }
        return false;
    }
}
