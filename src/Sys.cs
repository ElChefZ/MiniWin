using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// System controls used by the button panel (the "control centre"):
/// volume and microphone (Core Audio), the laptop's screen brightness (WMI)
/// and power profile. All local: nothing here uses the network.
/// </summary>
public static class Sys
{
    // ---------------------------------------------------------------- audio (Core Audio)

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection? devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore? props);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? id);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice? device);
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct PROPERTYKEY { public Guid Fmtid; public uint Pid; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit, Size = 24)] struct PROPVARIANT { [FieldOffset(0)] public ushort Vt; [FieldOffset(8)] public IntPtr Ptr; }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    /// <summary>The same component Windows' sound panel uses to change the default device.</summary>
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClient { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        // 10 methods we don't use (format, shared mode, properties): they only hold their place in the order
        [PreserveSig] int Unused1(); [PreserveSig] int Unused2(); [PreserveSig] int Unused3(); [PreserveSig] int Unused4(); [PreserveSig] int Unused5();
        [PreserveSig] int Unused6(); [PreserveSig] int Unused7(); [PreserveSig] int Unused8(); [PreserveSig] int Unused9(); [PreserveSig] int Unused10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
    }

    static string DeviceName(IMMDevice dev)
    {
        IPropertyStore? ps = null;
        try
        {
            if (dev.OpenPropertyStore(0 /*STGM_READ*/, out ps) != 0 || ps == null) return "";
            var key = new PROPERTYKEY { Fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 }; // friendly name
            if (ps.GetValue(ref key, out var v) != 0) return "";
            try { return v.Vt == 31 /*VT_LPWSTR*/ && v.Ptr != IntPtr.Zero ? Marshal.PtrToStringUni(v.Ptr) ?? "" : ""; }
            finally { PropVariantClear(ref v); }
        }
        finally { if (ps != null) Marshal.ReleaseComObject(ps); }
    }

    /// <summary>Active audio outputs (speakers, headphones, monitor…) and which one is the default.</summary>
    public static List<(string id, string name, bool isDefault)> Outputs()
    {
        var res = new List<(string, string, bool)>();
        object? en = null; IMMDeviceCollection? col = null; IMMDevice? def = null;
        try
        {
            en = new MMDeviceEnumeratorCom();
            var e = (IMMDeviceEnumerator)en;
            string? defId = null;
            if (e.GetDefaultAudioEndpoint(0, 1, out def) == 0 && def != null) def.GetId(out defId);
            if (e.EnumAudioEndpoints(0, 1 /*active only*/, out col) != 0 || col == null) return res;
            col.GetCount(out uint n);
            for (uint i = 0; i < n && i < 32; i++)
            {
                if (col.Item(i, out var d) != 0 || d == null) continue;
                try
                {
                    if (d.GetId(out string? id) != 0 || id == null) continue;
                    string name = DeviceName(d);
                    res.Add((id, name.Length > 0 ? name : "?", id == defId));
                }
                finally { Marshal.ReleaseComObject(d); }
            }
        }
        catch (Exception ex) { Log.Write("audio: " + ex.Message); }
        finally
        {
            if (def != null) Marshal.ReleaseComObject(def);
            if (col != null) Marshal.ReleaseComObject(col);
            if (en != null) Marshal.ReleaseComObject(en);
        }
        return res;
    }

    public static bool SetDefaultOutput(string id)
    {
        object? pc = null;
        try
        {
            pc = new PolicyConfigClient();
            var p = (IPolicyConfig)pc;
            return p.SetDefaultEndpoint(id, 0 /*eConsole*/) == 0 & p.SetDefaultEndpoint(id, 1 /*eMultimedia*/) == 0;
        }
        catch (Exception e) { Log.Write("audio: " + e.Message); return false; }
        finally { if (pc != null) Marshal.ReleaseComObject(pc); }
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>Volume of the default device: output (speakers/headphones) or input (microphone).</summary>
    static bool WithEndpoint(bool mic, Func<IAudioEndpointVolume, bool> use)
    {
        object? en = null; IMMDevice? dev = null; object? vol = null;
        try
        {
            en = new MMDeviceEnumeratorCom();
            // eRender = 0, eCapture = 1; role eMultimedia = 1 (output) / eConsole = 0 (microphone)
            if (((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(mic ? 1 : 0, mic ? 0 : 1, out dev) != 0 || dev == null) return false;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (dev.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out vol) != 0 || vol == null) return false;
            return use((IAudioEndpointVolume)vol);
        }
        catch (Exception e) { Log.Write("audio: " + e.Message); return false; }
        finally
        {
            if (vol != null) Marshal.ReleaseComObject(vol);
            if (dev != null) Marshal.ReleaseComObject(dev);
            if (en != null) Marshal.ReleaseComObject(en);
        }
    }

    public static bool GetVolume(bool mic, out double level, out bool mute)
    {
        double l = 0; bool m = false;
        bool ok = WithEndpoint(mic, v => v.GetMasterVolumeLevelScalar(out float f) == 0 && v.GetMute(out m) == 0 && (l = f) >= 0);
        level = Compat.Clamp(l, 0, 1); mute = m;
        return ok;
    }

    public static void SetVolume(bool mic, double level)
    {
        var ctx = Guid.Empty;
        WithEndpoint(mic, v => v.SetMasterVolumeLevelScalar((float)Compat.Clamp(level, 0, 1), ref ctx) == 0);
    }

    public static void SetMute(bool mic, bool mute)
    {
        var ctx = Guid.Empty;
        WithEndpoint(mic, v => v.SetMute(mute, ref ctx) >= 0);
    }

    // ---------------------------------------------------------------- per-app volume (mixer)

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object? session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(IntPtr group, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>Goes through each app playing (or able to play) sound on the default output.</summary>
    static void EachSession(Action<string, ISimpleAudioVolume> act)
    {
        object? en = null; IMMDevice? dev = null; object? mgr = null; IAudioSessionEnumerator? list = null;
        try
        {
            en = new MMDeviceEnumeratorCom();
            if (((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return;
            var iid = typeof(IAudioSessionManager2).GUID;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out mgr) != 0 || mgr == null) return;
            if (((IAudioSessionManager2)mgr).GetSessionEnumerator(out list) != 0 || list == null) return;
            list.GetCount(out int n);
            for (int i = 0; i < n && i < 64; i++)
            {
                if (list.GetSession(i, out object? o) != 0 || o == null) continue;
                try
                {
                    if (o is not IAudioSessionControl2 ctl || o is not ISimpleAudioVolume vol) continue;
                    if (ctl.GetState(out int st) != 0 || st == 2 /*encerrada*/) continue;
                    string name;
                    if (ctl.IsSystemSoundsSession() == 0) name = L.T("Sistema");
                    else
                    {
                        if (ctl.GetProcessId(out uint pid) != 0 || pid == 0) continue;
                        try { using var pr = Process.GetProcessById((int)pid); name = pr.ProcessName; } catch { continue; }
                        if (name.Length > 0) name = char.ToUpperInvariant(name[0]) + name.Substring(1);
                    }
                    if (name.Length > 0) act(name, vol);
                }
                finally { Marshal.ReleaseComObject(o); }
            }
        }
        catch (Exception e) { Log.Write("mixer: " + e.Message); }
        finally
        {
            if (list != null) Marshal.ReleaseComObject(list);
            if (mgr != null) Marshal.ReleaseComObject(mgr);
            if (dev != null) Marshal.ReleaseComObject(dev);
            if (en != null) Marshal.ReleaseComObject(en);
        }
    }

    /// <summary>Apps with sound, one per name (an app with several sessions, like the browser, becomes a single row).</summary>
    public static List<(string name, double vol, bool mute)> Apps()
    {
        var res = new List<(string name, double vol, bool mute)>();
        EachSession((name, v) =>
        {
            if (res.Any(x => x.name == name)) return;
            if (v.GetMasterVolume(out float f) != 0) return;
            v.GetMute(out bool m);
            res.Add((name, Compat.Clamp(f, 0, 1), m));
        });
        return res;
    }

    public static void SetAppVolume(string app, double level)
    {
        var ctx = Guid.Empty;
        EachSession((name, v) =>
        {
            if (name != app) return;
            v.SetMasterVolume((float)Compat.Clamp(level, 0, 1), ref ctx);
            v.SetMute(false, ref ctx);
        });
    }

    // ---------------------------------------------------------------- CPU and memory usage

    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    static long lastIdle, lastBusy;

    /// <summary>CPU usage (0–1) since the previous call; kernel time already includes idle.</summary>
    public static double Cpu()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return 0;
        long total = kernel + user, dIdle = idle - lastIdle, dTotal = total - lastBusy;
        lastIdle = idle; lastBusy = total;
        return dTotal <= 0 ? 0 : Compat.Clamp(1.0 - dIdle / (double)dTotal, 0, 1);
    }

    /// <summary>Memory in use (0–1).</summary>
    public static double Memory()
    {
        var m = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? Compat.Clamp(m.MemoryLoad / 100.0, 0, 1) : 0;
    }

    // ---------------------------------------------------------------- keyboard layout

    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[]? list);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);

    static string LayoutName(IntPtr hkl)
    {
        try { return new System.Globalization.CultureInfo((int)(hkl.ToInt64() & 0xFFFF)).Name.ToUpperInvariant(); }
        catch { return "?"; }
    }

    /// <summary>Installed layouts and which one the foreground window is using.</summary>
    public static List<(IntPtr hkl, string name, bool current)> Keyboards()
    {
        var res = new List<(IntPtr, string, bool)>();
        try
        {
            int n = GetKeyboardLayoutList(0, null);
            if (n <= 0 || n > 32) return res;
            var list = new IntPtr[n];
            n = GetKeyboardLayoutList(n, list);
            IntPtr cur = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _));
            for (int i = 0; i < n; i++) res.Add((list[i], LayoutName(list[i]), list[i] == cur));
        }
        catch (Exception e) { Log.Write("keyboard: " + e.Message); }
        return res;
    }

    /// <summary>Asks the foreground window to switch layout (like Windows' own switcher does).</summary>
    public static void SetKeyboard(IntPtr hkl)
    {
        IntPtr fg = GetForegroundWindow();
        if (fg != IntPtr.Zero) PostMessageW(fg, 0x0050 /*WM_INPUTLANGCHANGEREQUEST*/, IntPtr.Zero, hkl);
    }

    // ---------------------------------------------------------------- network (local reading only)

    public sealed class NetInfo
    {
        public string Kind = "", Adapter = "", Ip = "", Gateway = "", Dns = "", Link = "", Now = "", Total = "";
    }

    static long netRx, netTx, netAt; static string netId = "";

    static string Bytes(double v)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return v.ToString(i == 0 || v >= 100 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + u[i];
    }

    /// <summary>
    /// Connection in use: type, adapter, IP, gateway, DNS, link speed, current traffic and total since the PC started.
    /// Reads only the counters Windows already keeps; sends nothing over the network.
    /// </summary>
    public static NetInfo Network()
    {
        var res = new NetInfo();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                var gw = props.GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0");
                var ip = props.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                if (gw == null || ip == null) continue;
                res.Kind = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet";
                res.Adapter = ni.Description;
                res.Ip = ip.Address.ToString(); res.Gateway = gw.Address.ToString();
                res.Dns = string.Join(", ", props.DnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork).Select(d => d.ToString()).Take(2));
                if (ni.Speed > 0) res.Link = ni.Speed >= 1_000_000_000 ? (ni.Speed / 1e9).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " Gbps" : (ni.Speed / 1_000_000) + " Mbps";
                var st = ni.GetIPv4Statistics();
                long rx = st.BytesReceived, tx = st.BytesSent, now = Compat.Tick;
                if (netId == ni.Id && now > netAt)
                {
                    double sec = (now - netAt) / 1000.0;
                    res.Now = "↓ " + Bytes(Math.Max(0, rx - netRx) / sec) + "/s    ↑ " + Bytes(Math.Max(0, tx - netTx) / sec) + "/s";
                }
                netId = ni.Id; netRx = rx; netTx = tx; netAt = now;
                res.Total = "↓ " + Bytes(rx) + "    ↑ " + Bytes(tx);
                return res;
            }
        }
        catch (Exception e) { Log.Write("network: " + e.Message); }
        return res;
    }

    // ---------------------------------------------------------------- display (resolution and refresh rate)

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string? device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string? device, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr param);

    public sealed class Display
    {
        public string Device = "";
        public int W, H, Hz;
        /// <summary>All modes the monitor accepts: (width, height) → rates.</summary>
        public Dictionary<(int w, int h), List<int>> Modes = new();
        /// <summary>Up to 6 resolutions (the largest + the current one) and up to 4 rates of the current resolution.</summary>
        public List<(int w, int h)> Sizes = new();
        public List<int> Rates = new();
    }

    static DEVMODE NewMode() => new() { dmDeviceName = "", dmFormName = "", dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    public static Display? GetDisplay(string device)
    {
        try
        {
            var cur = NewMode();
            if (!EnumDisplaySettingsW(device, -1 /*modo atual*/, ref cur)) return null;
            var d = new Display { Device = device, W = cur.dmPelsWidth, H = cur.dmPelsHeight, Hz = cur.dmDisplayFrequency };
            for (int i = 0; i < 2000; i++)
            {
                var m = NewMode();
                if (!EnumDisplaySettingsW(device, i, ref m)) break;
                if (m.dmBitsPerPel != cur.dmBitsPerPel || m.dmPelsWidth < 1024 || m.dmPelsHeight < 720 || m.dmDisplayFrequency < 24) continue;
                var key = (m.dmPelsWidth, m.dmPelsHeight);
                if (!d.Modes.TryGetValue(key, out var rates)) d.Modes[key] = rates = new List<int>();
                if (!rates.Contains(m.dmDisplayFrequency)) rates.Add(m.dmDisplayFrequency);
            }
            d.Sizes = d.Modes.Keys.OrderByDescending(k => (long)k.w * k.h).ThenByDescending(k => k.w).Take(6).ToList();
            if (!d.Sizes.Contains((d.W, d.H)) && d.Modes.ContainsKey((d.W, d.H))) d.Sizes[d.Sizes.Count - 1] = (d.W, d.H);
            if (d.Modes.TryGetValue((d.W, d.H), out var rs))
            {
                d.Rates = rs.OrderByDescending(x => x).Take(4).ToList();
                if (!d.Rates.Contains(d.Hz) && rs.Contains(d.Hz)) d.Rates[d.Rates.Count - 1] = d.Hz;
            }
            return d;
        }
        catch (Exception e) { Log.Write("display: " + e.Message); return null; }
    }

    /// <summary>Changes resolution/rate. <paramref name="save"/> = false: only until restart (to test before confirming).</summary>
    public static bool SetDisplay(string device, int w, int h, int hz, bool save)
    {
        try
        {
            var m = NewMode();
            if (!EnumDisplaySettingsW(device, -1, ref m)) return false;
            m.dmPelsWidth = w; m.dmPelsHeight = h; m.dmDisplayFrequency = hz;
            m.dmFields = 0x80000 | 0x100000 | 0x400000; // width, height, frequency
            if (ChangeDisplaySettingsExW(device, ref m, IntPtr.Zero, 2 /*CDS_TEST*/, IntPtr.Zero) != 0) return false;
            return ChangeDisplaySettingsExW(device, ref m, IntPtr.Zero, save ? 1u /*CDS_UPDATEREGISTRY*/ : 0u, IntPtr.Zero) == 0;
        }
        catch (Exception e) { Log.Write("display: " + e.Message); return false; }
    }

    // ---------------------------------------------------------------- brightness

    /// <summary>Current brightness in % (0–100); -1 = the screen doesn't support brightness control (or it hasn't been read yet).</summary>
    public static volatile int Brightness = -1;
    static int pendingSet = -1;
    static volatile bool wantRead;
    static readonly AutoResetEvent wake = new(false);
    static Thread? worker;

    /// <summary>Reads the brightness in the background (WMI is slow); the result shows in <see cref="Brightness"/>.</summary>
    public static void RefreshBrightness() { wantRead = true; Kick(); }

    public static void SetBrightness(int pct)
    {
        pct = Compat.Clamp(pct, 0, 100);
        Brightness = pct;
        Interlocked.Exchange(ref pendingSet, pct); // only the last value of the drag is applied
        Kick();
    }

    static void Kick()
    {
        if (worker == null)
        {
            worker = new Thread(Loop) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        wake.Set();
    }

    static void Loop()
    {
        for (; ; )
        {
            wake.WaitOne();
            for (; ; )
            {
                try
                {
                    int v = Interlocked.Exchange(ref pendingSet, -1);
                    if (v >= 0) { ApplyBrightness(v); continue; }
                    if (wantRead)
                    {
                        wantRead = false;
                        int r = ReadBrightness();
                        if (Volatile.Read(ref pendingSet) < 0) Brightness = r;
                        continue;
                    }
                }
                catch (Exception e) { Log.Write("brightness: " + e.Message); }
                break;
            }
        }
    }

    const BindingFlags Call = BindingFlags.InvokeMethod, Get = BindingFlags.GetProperty;

    /// <summary>The laptop's own screen: WMI brightness classes (root\wmi). They don't exist on a desktop PC.</summary>
    static IEnumerable<object> WmiBrightness(string cls)
    {
        var t = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
        if (t == null) yield break;
        object? loc = Activator.CreateInstance(t);
        if (loc == null) yield break;
        object? svc = t.InvokeMember("ConnectServer", Call, null, loc, new object[] { ".", "root\\wmi" });
        object? set = svc?.GetType().InvokeMember("ExecQuery", Call, null, svc, new object[] { "SELECT * FROM " + cls });
        if (set is IEnumerable en) foreach (object? o in en) if (o != null) yield return o;
    }

    static int ReadBrightness()
    {
        // only the laptop's own screen: on a desktop PC the brightness row doesn't show
        try
        {
            foreach (var o in WmiBrightness("WmiMonitorBrightness"))
                return Compat.Clamp(Convert.ToInt32(o.GetType().InvokeMember("CurrentBrightness", Get, null, o, null)), 0, 100);
        }
        catch { /* no built-in screen */ }
        return -1;
    }

    static void ApplyBrightness(int pct)
    {
        try
        {
            foreach (var o in WmiBrightness("WmiMonitorBrightnessMethods"))
                o.GetType().InvokeMember("WmiSetBrightness", Call, null, o, new object[] { 1, pct });
        }
        catch { /* no built-in screen */ }
    }

    // ---------------------------------------------------------------- power

    static readonly Guid PlanSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a"), PlanBalanced = new("381b4222-f694-41f0-9685-ff5bb260df2e"),
        PlanHigh = new("8c5e7fca-e8bf-4a96-9a85-a6e23a8c635c"), PlanUltimate = new("e9a42b02-d5df-448d-aa00-03f14749eb61"),
        ModeEfficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a"), ModePerformance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid guid);
    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid guid);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(ref Guid guid);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    static Guid ActivePlan()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr p) != 0 || p == IntPtr.Zero) return Guid.Empty;
        try { return Marshal.PtrToStructure<Guid>(p); } finally { LocalFree(p); }
    }

    /// <summary>0 = power saver, 1 = balanced, 2 = performance.</summary>
    public static int GetProfile()
    {
        try
        {
            var plan = ActivePlan();
            if (plan == PlanSaver) return 0;
            if (plan == PlanHigh || plan == PlanUltimate) return 2;
            try
            {
                // Windows 11 "Power mode" (on top of the Balanced plan)
                if (PowerGetEffectiveOverlayScheme(out Guid mode) == 0) return mode == ModeEfficiency ? 0 : mode == ModePerformance ? 2 : 1;
            }
            catch (EntryPointNotFoundException) { }
        }
        catch (Exception e) { Log.Write("power: " + e.Message); }
        return 1;
    }

    public static bool SetProfile(int profile)
    {
        try
        {
            var balanced = PlanBalanced;
            // first tries the Windows 11 "Power mode"; if the PC doesn't have it, switches the classic plan
            try
            {
                var mode = profile == 0 ? ModeEfficiency : profile == 2 ? ModePerformance : Guid.Empty;
                if (ActivePlan() != PlanBalanced) PowerSetActiveScheme(IntPtr.Zero, ref balanced);
                if (PowerSetActiveOverlayScheme(ref mode) == 0 && GetProfile() == profile) return true;
            }
            catch (EntryPointNotFoundException) { }
            var plan = profile == 0 ? PlanSaver : profile == 2 ? PlanHigh : PlanBalanced;
            return PowerSetActiveScheme(IntPtr.Zero, ref plan) == 0;
        }
        catch (Exception e) { Log.Write("power: " + e.Message); return false; }
    }

    /// <summary>"80%" (with "+" while charging) or null on a PC without a battery.</summary>
    public static string? Battery()
    {
        if (!GetSystemPowerStatus(out var ps) || (ps.BatteryFlag & 128) != 0 || ps.BatteryLifePercent > 100) return null;
        string t = ps.BatteryLifePercent + "%" + (ps.ACLineStatus == 1 ? " +" : "");
        // time left (only on battery, when Windows already has the estimate)
        if (ps.ACLineStatus != 1 && ps.BatteryLifeTime != uint.MaxValue && ps.BatteryLifeTime > 0)
            t += "   \u00B7   " + ps.BatteryLifeTime / 3600 + "h" + (ps.BatteryLifeTime % 3600 / 60).ToString("00");
        return t;
    }
}
