using System;
using System.Collections.Generic;

namespace MiniWin;

/// <summary>Small helpers missing from .NET Framework 4.8.</summary>
public static class Compat
{
    public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

    public static bool Remove<K, V>(this Dictionary<K, V> d, K key, out V value) where K : notnull
    {
        if (d.TryGetValue(key, out value!)) { d.Remove(key); return true; }
        return false;
    }

    public static bool TryAdd<K, V>(this Dictionary<K, V> d, K key, V value) where K : notnull
    {
        if (d.ContainsKey(key)) return false;
        d[key] = value;
        return true;
    }

    public static void Deconstruct<K, V>(this KeyValuePair<K, V> p, out K key, out V value) { key = p.Key; value = p.Value; }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    public static long Tick => (long)GetTickCount64();
}

/// <summary>Releases the COM objects of late-bound shell calls (Shell.Application, WScript.Shell), so a scan leaks nothing.</summary>
public static class Com
{
    public static void Free(params object?[] objs)
    {
        foreach (var o in objs)
            if (o != null && System.Runtime.InteropServices.Marshal.IsComObject(o))
                try { System.Runtime.InteropServices.Marshal.ReleaseComObject(o); } catch { }
    }
}
