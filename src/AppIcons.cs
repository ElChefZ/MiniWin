using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using static MiniWin.N;

namespace MiniWin;

/// <summary>An app pinned to the panel (opens with one click).</summary>
public sealed class PinItem
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public bool IsLink { get; set; }
}

/// <summary>Apps pinned to the panel, in the order the user chose. Kept in %APPDATA%\MiniWin\pins.json.</summary>
public static class Pins
{
    public const int Max = 24;
    static List<PinItem>? items;
    static string FilePath => Path.Combine(Config.Dir, "pins.json");

    public static List<PinItem> Items
    {
        get
        {
            if (items != null) return items;
            try
            {
                if (File.Exists(FilePath)) items = Json.Read<List<PinItem>>(File.ReadAllText(FilePath));
                else
                {
                    // first run: bring in the apps the person uses most on the Windows taskbar
                    items = Seed();
                    Save();
                }
            }
            catch (Exception e) { Log.Write("pins: " + e.Message); }
            return items ??= new();
        }
    }

    // ---------- first run: File Explorer + default browser + the most used taskbar apps (5 in total)

    const int SeedCount = 5;
    const System.Reflection.BindingFlags Call = System.Reflection.BindingFlags.InvokeMethod, Get = System.Reflection.BindingFlags.GetProperty;

    static string Rot13(string t)
    {
        var a = t.ToCharArray();
        for (int i = 0; i < a.Length; i++)
        {
            char ch = a[i];
            if (ch >= 'a' && ch <= 'z') a[i] = (char)('a' + (ch - 'a' + 13) % 26);
            else if (ch >= 'A' && ch <= 'Z') a[i] = (char)('A' + (ch - 'A' + 13) % 26);
        }
        return new string(a);
    }

    /// <summary>How many times each program/shortcut was opened, according to Windows itself (the same data as the Start menu's "most used").</summary>
    static List<(string name, int runs)> WindowsUsage()
    {
        var res = new List<(string, int)>();
        try
        {
            using var ua = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
            if (ua == null) return res;
            foreach (string id in ua.GetSubKeyNames())
            {
                using var count = ua.OpenSubKey(id + @"\Count");
                if (count == null) continue;
                foreach (string v in count.GetValueNames())
                    if (count.GetValue(v) is byte[] data && data.Length >= 8)
                    {
                        int runs = BitConverter.ToInt32(data, 4);
                        if (runs > 0 && runs < 1000000) res.Add((Rot13(v).ToLowerInvariant(), runs));
                    }
            }
        }
        catch (Exception e) { Log.Write("Windows usage: " + e.Message); }
        return res;
    }

    /// <summary>Program that opens "https" links (the default browser), or "".</summary>
    static string DefaultBrowser()
    {
        try
        {
            using var uc = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
            string prog = uc?.GetValue("ProgId") as string ?? "";
            if (prog.Length == 0) return "";
            using var cmd = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(prog + @"\shell\open\command");
            string line = (cmd?.GetValue(null) as string ?? "").Trim();
            string exe;
            if (line.StartsWith("\"", StringComparison.Ordinal)) { int end = line.IndexOf('"', 1); exe = end > 1 ? line.Substring(1, end - 1) : ""; }
            else { int end = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); exe = end > 0 ? line.Substring(0, end + 4) : ""; }
            exe = Environment.ExpandEnvironmentVariables(exe);
            return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe) ? exe : "";
        }
        catch { return ""; }
    }

    static List<PinItem> Seed()
    {
        var res = new List<PinItem>();
        try
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            string browser = DefaultBrowser();
            // shortcuts pinned to the taskbar, with the program each one points to
            var bar = new List<(string name, string lnk, string exe)>();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if (Directory.Exists(dir))
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                object? sh = t == null ? null : Activator.CreateInstance(t);
                try
                {
                    foreach (string f in Directory.GetFiles(dir, "*.lnk"))
                    {
                        string exe = "";
                        object? lnk = null;
                        try
                        {
                            lnk = sh?.GetType().InvokeMember("CreateShortcut", Call, null, sh, new object[] { f });
                            exe = lnk?.GetType().InvokeMember("TargetPath", Get, null, lnk, null) as string ?? "";
                        }
                        catch { }
                        finally { Com.Free(lnk); }
                        bar.Add((Path.GetFileNameWithoutExtension(f), f, exe));
                    }
                }
                finally { Com.Free(sh); }
            }
            bool Is(string a, string b) => a.Length > 0 && a.Equals(b, StringComparison.OrdinalIgnoreCase);

            // 1) File Explorer, always
            res.Add(new PinItem { Name = bar.FirstOrDefault(b => Is(b.exe, explorer)).name ?? L.T("Explorador de Arquivos"), Target = "Microsoft.Windows.Explorer", IsLink = false });
            // 2) default browser, always (through its taskbar shortcut if there is one; otherwise the program itself)
            if (browser.Length > 0)
            {
                var b = bar.FirstOrDefault(x => Is(x.exe, browser));
                if (b.lnk != null) res.Add(new PinItem { Name = b.name, Target = b.lnk, IsLink = true });
                else
                {
                    string name = "";
                    try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(browser).FileDescription ?? ""; } catch { }
                    res.Add(new PinItem { Name = name.Length > 0 ? name : Path.GetFileNameWithoutExtension(browser), Target = browser, IsLink = true });
                }
            }
            // 3) the rest of the taskbar, most opened first
            var usage = WindowsUsage();
            int Runs((string name, string lnk, string exe) b)
            {
                string lnkEnd = "\\" + Path.GetFileName(b.lnk).ToLowerInvariant(), exeEnd = b.exe.Length > 0 ? "\\" + Path.GetFileName(b.exe).ToLowerInvariant() : "\u0000";
                int n = 0;
                foreach (var (name, runs) in usage) if (name.EndsWith(lnkEnd, StringComparison.Ordinal) || name.EndsWith(exeEnd, StringComparison.Ordinal)) n += runs;
                return n;
            }
            foreach (var b in bar.Where(x => !Is(x.exe, explorer) && !Is(x.exe, browser)).OrderByDescending(Runs).ThenBy(x => x.name, StringComparer.OrdinalIgnoreCase))
            {
                if (res.Count >= SeedCount) break;
                res.Add(new PinItem { Name = b.name, Target = b.lnk, IsLink = true });
            }
        }
        catch (Exception e) { Log.Write("initial pins: " + e.Message); }
        return res;
    }

    static void Save()
    {
        try { File.WriteAllText(FilePath, Json.Write(Items, true)); }
        catch (Exception e) { Log.Write("pins: " + e.Message); }
    }

    public static bool Contains(string target) => Items.Any(p => p.Target == target);

    /// <summary>Pins it if it wasn't pinned; unpins it if it was.</summary>
    public static void Toggle(string name, string target, bool isLink)
    {
        int i = Items.FindIndex(p => p.Target == target);
        if (i >= 0) Items.RemoveAt(i);
        else if (Items.Count < Max) Items.Add(new PinItem { Name = name, Target = target, IsLink = isLink });
        Save();
    }

    public static void RemoveAt(int index)
    {
        if (index < 0 || index >= Items.Count) return;
        Items.RemoveAt(index);
        Save();
    }

    /// <summary>Drag and drop: moves the item from one position to another.</summary>
    public static void Move(int from, int to)
    {
        if (from < 0 || from >= Items.Count || to < 0 || to >= Items.Count || from == to) return;
        var it = Items[from];
        Items.RemoveAt(from);
        Items.Insert(to, it);
        Save();
    }
}

/// <summary>
/// App icons (the same as the Start menu's), loaded in the background and kept in memory.
/// Returns pixels ready to paint over a panel (color multiplied by transparency).
/// </summary>
public static class AppIcons
{
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);
    [DllImport("gdi32.dll")] static extern int GetObjectW(IntPtr obj, int size, out BITMAP bm);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, [Out] uint[] bits, ref BITMAPINFO info, uint usage);

    static readonly Dictionary<(string key, int size), uint[]?> cache = new();
    static readonly Queue<(string target, bool link, int size)> queue = new();
    static readonly HashSet<(string, int)> pending = new();
    static readonly AutoResetEvent wake = new(false);
    static Thread? worker;

    /// <summary>Called (on the background thread) when new icons arrive, so whoever is on screen can redraw.</summary>
    public static Action? Loaded;

    /// <summary>The app's icon at size×size, or null while it is still loading (or if the app has no icon).</summary>
    public static uint[]? Get(string target, bool isLink, int size)
    {
        if (size <= 0 || size > 256 || target.Length == 0) return null;
        lock (cache)
        {
            if (cache.TryGetValue((target, size), out var img)) return img;
            if (pending.Add((target, size))) queue.Enqueue((target, isLink, size));
        }
        if (worker == null)
        {
            worker = new Thread(Loop) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        wake.Set();
        return null;
    }

    static void Loop()
    {
        for (; ; )
        {
            wake.WaitOne();
            int batch = 0;
            for (; ; )
            {
                (string target, bool link, int size) job;
                lock (cache)
                {
                    if (queue.Count == 0) break;
                    job = queue.Dequeue();
                }
                uint[]? img = null;
                try { img = Load(job.target, job.link, job.size); }
                catch (Exception e) { Log.Write("icon: " + e.Message); }
                lock (cache)
                {
                    if (cache.Count > 1500) cache.Clear();
                    cache[(job.target, job.size)] = img;
                    pending.Remove((job.target, job.size));
                }
                if (++batch % 10 == 0) try { Loaded?.Invoke(); } catch { }
            }
            if (batch > 0) try { Loaded?.Invoke(); } catch { }
        }
    }

    static uint[]? Load(string target, bool link, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(link ? target : "shell:AppsFolder\\" + target, IntPtr.Zero, ref iid, out var item) != 0 || item == null) return null;
        IntPtr hbm = IntPtr.Zero;
        try
        {
            if (item.GetImage(new SIZE { cx = size, cy = size }, 0x4 /*SIIGBF_ICONONLY*/, out hbm) != 0 || hbm == IntPtr.Zero) return null;
            if (GetObjectW(hbm, Marshal.SizeOf<BITMAP>(), out var bm) == 0 || bm.Width <= 0 || bm.Height == 0) return null;
            int w = bm.Width, h = Math.Abs(bm.Height);
            if (w > 1024 || h > 1024) return null;
            var raw = new uint[w * h];
            var bi = new BITMAPINFO();
            bi.bmiHeader.biSize = 40; bi.bmiHeader.biWidth = w; bi.bmiHeader.biHeight = -h; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
            IntPtr screen = GetDC(IntPtr.Zero);
            int got = GetDIBits(screen, hbm, 0, (uint)h, raw, ref bi, 0);
            ReleaseDC(IntPtr.Zero, screen);
            if (got == 0) return null;

            // no transparency channel: all opaque. Color not yet multiplied by transparency: multiply now.
            bool anyAlpha = false, straight = false;
            foreach (uint p in raw)
            {
                uint a = p >> 24;
                if (a != 0) anyAlpha = true;
                if (((p >> 16) & 255) > a || ((p >> 8) & 255) > a || (p & 255) > a) straight = true;
            }
            for (int i = 0; i < raw.Length; i++)
            {
                uint p = raw[i];
                if (!anyAlpha) { raw[i] = p | 0xFF000000; continue; }
                if (!straight) continue;
                uint a = p >> 24;
                raw[i] = (a << 24) | ((((p >> 16) & 255) * a / 255) << 16) | ((((p >> 8) & 255) * a / 255) << 8) | ((p & 255) * a / 255);
            }
            if (w == size && h == size) return raw;
            // different size than requested: scale by nearest pixel
            var res = new uint[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    res[y * size + x] = raw[Math.Min(h - 1, y * h / size) * w + Math.Min(w - 1, x * w / size)];
            return res;
        }
        finally
        {
            if (hbm != IntPtr.Zero) DeleteObject(hbm);
            Marshal.ReleaseComObject(item);
        }
    }
}

/// <summary>Tells whether an open window belongs to a pinned app (so the panel marks the pinned app as "in use", like a dock).</summary>
public static class AppMatch
{
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr p, uint flags, System.Text.StringBuilder name, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref uint len, System.Text.StringBuilder id);

    static readonly Dictionary<string, string> pinExe = new();                       // pinned target -> path of the .exe ("" = couldn't tell)
    static readonly Dictionary<(IntPtr, uint), (string exe, string id)> wins = new(); // window -> program and app identity

    const System.Reflection.BindingFlags Call = System.Reflection.BindingFlags.InvokeMethod, Get = System.Reflection.BindingFlags.GetProperty;

    static string PinExe(PinItem p)
    {
        if (pinExe.TryGetValue(p.Target, out var known)) return known;
        string exe = "";
        object? sh = null, lnk = null, folder = null, item = null;
        try
        {
            if (p.IsLink && p.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = p.Target;
            else if (p.IsLink)
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                sh = t == null ? null : Activator.CreateInstance(t);
                lnk = sh?.GetType().InvokeMember("CreateShortcut", Call, null, sh, new object[] { p.Target });
                exe = lnk?.GetType().InvokeMember("TargetPath", Get, null, lnk, null) as string ?? "";
            }
            else if (p.Target.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase))
                exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            else
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                sh = t == null ? null : Activator.CreateInstance(t);
                folder = sh?.GetType().InvokeMember("NameSpace", Call, null, sh, new object[] { "shell:AppsFolder" });
                item = folder?.GetType().InvokeMember("ParseName", Call, null, folder, new object[] { p.Target });
                exe = item?.GetType().InvokeMember("ExtendedProperty", Call, null, item, new object[] { "System.Link.TargetParsingPath" }) as string ?? "";
            }
        }
        catch (Exception e) { Log.Write("pin " + p.Name + ": " + e.Message); }
        finally { Com.Free(item, folder, lnk, sh); }
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = "";
        return pinExe[p.Target] = exe;
    }

    static (string exe, string id) Proc(uint pid)
    {
        string exe = "", id = "";
        IntPtr h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
        if (h == IntPtr.Zero) return (exe, id);
        try
        {
            var sb = new System.Text.StringBuilder(1024); uint n = (uint)sb.Capacity;
            if (QueryFullProcessImageNameW(h, 0, sb, ref n)) exe = sb.ToString();
            try
            {
                var ib = new System.Text.StringBuilder(260); uint m = (uint)ib.Capacity;
                if (GetApplicationUserModelId(h, ref m, ib) == 0) id = ib.ToString();
            }
            catch (EntryPointNotFoundException) { }
        }
        finally { CloseHandle(h); }
        return (exe, id);
    }

    static (string exe, string id) Win(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (wins.TryGetValue((hwnd, pid), out var w)) return w;
        if (wins.Count > 300) wins.Clear();
        w = Proc(pid);
        if (w.exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            // hosted Store app: the real program is the owner of the inner window
            IntPtr core = FindWindowExW(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (core == IntPtr.Zero) return w; // still opening: try again later, without caching
            GetWindowThreadProcessId(core, out uint inner);
            if (inner != 0 && inner != pid) w = Proc(inner);
        }
        return wins[(hwnd, pid)] = w;
    }

    // identity the window itself declares (Chrome, Edge, Office… use this; "Chrome" or "Chrome.<profile>")
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        int GetCount(out uint count);
        int GetAt(uint index, out PROPERTYKEY key);
        int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
        int Commit();
    }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);

    static readonly Dictionary<IntPtr, string> winIds = new();

    static string WindowAppId(IntPtr hwnd)
    {
        if (winIds.TryGetValue(hwnd, out var known)) return known;
        string id = "";
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) == 0 && store != null)
            {
                var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 }; // PKEY_AppUserModel_ID
                if (store.GetValue(ref key, out var pv) == 0)
                {
                    if (pv.vt == 31 /*VT_LPWSTR*/ && pv.p != IntPtr.Zero) id = Marshal.PtrToStringUni(pv.p) ?? "";
                    PropVariantClear(ref pv);
                }
                Marshal.ReleaseComObject(store);
            }
        }
        catch { }
        if (winIds.Count > 300) winIds.Clear();
        return winIds[hwnd] = id;
    }

    static readonly Dictionary<string, string> exeNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The program's name as it presents itself ("Google Chrome"), to compare with the pinned app's name.</summary>
    static string ExeName(string exe)
    {
        if (exeNames.TryGetValue(exe, out var n)) return n;
        try
        {
            var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            n = (v.FileDescription ?? "").Trim();
            if (n.Length == 0) n = (v.ProductName ?? "").Trim();
        }
        catch { n = ""; }
        return exeNames[exe] = n;
    }

    public static bool Same(PinItem p, IntPtr hwnd)
    {
        var w = Win(hwnd);
        if (w.id.Length > 0 && w.id.Equals(p.Target, StringComparison.OrdinalIgnoreCase)) return true;
        // the window declares the same identity as the pinned app (Chrome profiles become "Chrome.xxxx")
        string wid = WindowAppId(hwnd);
        if (wid.Length > 0 && (wid.Equals(p.Target, StringComparison.OrdinalIgnoreCase) || wid.StartsWith(p.Target + ".", StringComparison.OrdinalIgnoreCase)
            || (p.Target.Length > 0 && p.Target.StartsWith(wid + ".", StringComparison.OrdinalIgnoreCase)))) return true;
        if (w.exe.Length == 0) return false;
        string exe = PinExe(p);
        if (exe.Length == 0)
        {
            // couldn't tell the pinned app's program: compare by name ("Google Chrome" = "Google Chrome")
            string pn = ExeName(w.exe);
            return pn.Length > 2 && pn.Equals(p.Name.Trim(), StringComparison.OrdinalIgnoreCase);
        }
        if (exe.Equals(w.exe, StringComparison.OrdinalIgnoreCase)) return true;
        // shortcut pointing to a "launcher" in the parent folder (self-updating apps): same name, inside the same folder
        try
        {
            string dir = Path.GetDirectoryName(exe) ?? "";
            return dir.Length > 3 && Path.GetFileName(exe).Equals(Path.GetFileName(w.exe), StringComparison.OrdinalIgnoreCase)
                && w.exe.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}
