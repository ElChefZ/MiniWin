using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using static MiniWin.N;

namespace MiniWin;

/// <summary>One hour of battery history (kept in %APPDATA%\MiniWin\battery.json).</summary>
public sealed class BatteryHour
{
    public long Hour { get; set; }      // hours since 01/01/0001 (local time)
    public double Sum { get; set; }     // sum of charge readings (%), one per minute
    public int N { get; set; }          // readings in the hour
    public int Ac { get; set; }         // readings while plugged in
    public int Screen { get; set; }     // minutes with the screen on
    public double Used { get; set; }    // percentage points used on battery
}

public sealed class BatteryLog
{
    public List<BatteryHour> Hours { get; set; } = new();
    public double SleepHours { get; set; } // last sleep: duration…
    public int SleepDrop { get; set; } = -1; // …and how much battery it used (-1 = none yet)
}

/// <summary>
/// Laptop battery: size, health, charge, time and the history of the last 24 hours.
/// Everything comes from Windows itself; the history is recorded by MiniWin while it is running.
/// </summary>
public static class Power
{
    public sealed class State
    {
        public int Percent; public bool OnAc, Charging;
        public int FullMWh, DesignMWh, Cycles;   // 0 = the device doesn't report it
        public int RateMW;                       // + charging, − draining
        public int SecondsLeft = -1, SecondsToFull = -1;
        public double[] Level = new double[24];  // average charge per hour (−1 = no data), oldest first
        public bool[] Plugged = new bool[24];
        public double[] ScreenOn = new double[24]; // fraction of the hour with the screen on
        public int ScreenMinutes, Used;
        public double SleepHours; public int SleepDrop = -1;
        public bool IsDemo;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct SYSTEM_BATTERY_STATE
    {
        public byte AcOnLine, BatteryPresent, Charging, Discharging, Spare1, Spare2, Spare3, Tag;
        public uint MaxCapacity, RemainingCapacity; public int Rate; public uint EstimatedTime, DefaultAlert1, DefaultAlert2;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid ClassGuid; public int Flags; public IntPtr Reserved; }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct BATTERY_QUERY_INFORMATION { public uint BatteryTag; public int InformationLevel; public int AtRate; }

    [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int level, IntPtr inBuf, uint inLen, out SYSTEM_BATTERY_STATE outBuf, uint outLen);
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiGetClassDevsW(ref Guid cls, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid cls, uint index, ref SP_DEVICE_INTERFACE_DATA data);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint size, out uint needed, IntPtr devInfo);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr dev, uint code, ref uint inBuf, uint inLen, out uint outBuf, uint outLen, out uint returned, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr dev, uint code, ref BATTERY_QUERY_INFORMATION inBuf, uint inLen, [Out] byte[] outBuf, uint outLen, out uint returned, IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, uint flags);

    static string FilePath => Path.Combine(Config.Dir, "battery.json");
    static BatteryLog? log;
    static DateTime lastSample = DateTime.MinValue, lastSave = DateTime.MinValue, lastSeen = DateTime.MinValue, lastStatic = DateTime.MinValue;
    static int lastPct = -1, seenPct = -1, design, cycles;
    static bool watching;

    /// <summary>false while the screen is off (reported by Windows).</summary>
    public static bool DisplayOn = true;

    static BatteryLog Log_
    {
        get
        {
            if (log != null) return log;
            try { if (File.Exists(FilePath)) log = Json.Read<BatteryLog>(File.ReadAllText(FilePath)); }
            catch (Exception e) { Log.Write("battery: " + e.Message); }
            return log ??= new();
        }
    }

    static bool Live(out SYSTEM_BATTERY_STATE st)
    {
        st = default;
        try { return CallNtPowerInformation(5 /*SystemBatteryState*/, IntPtr.Zero, 0, out st, (uint)Marshal.SizeOf<SYSTEM_BATTERY_STATE>()) == 0 && st.BatteryPresent != 0; }
        catch { return false; }
    }

    static int Pct(SYSTEM_BATTERY_STATE st) =>
        st.MaxCapacity == 0 ? 0 : (int)Compat.Clamp(Math.Round(st.RemainingCapacity * 100.0 / st.MaxCapacity), 0, 100);

    /// <summary>Windows notice that the screen turned on or off (WM_POWERBROADCAST).</summary>
    public static void OnBroadcast(IntPtr w, IntPtr l)
    {
        if (w.ToInt64() != 0x8013 /*PBT_POWERSETTINGCHANGE*/ || l == IntPtr.Zero) return;
        try
        {
            var id = Marshal.PtrToStructure<Guid>(l);
            if (id == ConsoleDisplay && Marshal.ReadInt32(l, 16) >= 4) DisplayOn = Marshal.ReadInt32(l, 20) != 0;
        }
        catch { }
    }

    static Guid ConsoleDisplay = new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    /// <summary>Called every second: records one reading per minute and notices when the laptop woke from sleep.</summary>
    public static void Sample()
    {
        var now = DateTime.Now;
        if (!watching)
        {
            watching = true;
            try
            {
                IntPtr main = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "MiniWinMain", null);
                if (main != IntPtr.Zero) RegisterPowerSettingNotification(main, ref ConsoleDisplay, 0);
            }
            catch (Exception e) { Log.Write("battery: " + e.Message); }
        }
        // the clock "jumped" more than 3 minutes between two seconds: the laptop was asleep
        bool slept = lastSeen != DateTime.MinValue && (now - lastSeen).TotalMinutes > 3 && (now - lastSeen).TotalDays < 7;
        if (!slept && (now - lastSample).TotalSeconds < 60) { lastSeen = now; return; }
        if (!Live(out var st)) { lastSeen = now; lastSample = now; return; }
        int pct = Pct(st);
        var lg = Log_;
        if (slept && seenPct >= 0)
        {
            lg.SleepHours = Math.Round((now - lastSeen).TotalHours, 2);
            lg.SleepDrop = Math.Max(0, seenPct - pct);
            lastPct = -1; // the sleep drain is not counted again as "used"
        }
        lastSeen = now; seenPct = pct;
        if (!slept && (now - lastSample).TotalSeconds < 60) return;

        long hour = now.Ticks / TimeSpan.TicksPerHour;
        var h = lg.Hours.Count > 0 && lg.Hours[lg.Hours.Count - 1].Hour == hour ? lg.Hours[lg.Hours.Count - 1] : null;
        if (h == null) { h = new BatteryHour { Hour = hour }; lg.Hours.Add(h); }
        h.Sum += pct; h.N++;
        if (st.AcOnLine != 0) h.Ac++;
        if (DisplayOn) h.Screen++;
        if (st.AcOnLine == 0 && lastPct > pct && (now - lastSample).TotalMinutes < 3) h.Used += lastPct - pct;
        lastPct = pct; lastSample = now;
        lg.Hours.RemoveAll(x => x.Hour <= hour - 48 || x.Hour > hour);
        if (slept || (now - lastSave).TotalMinutes >= 5)
        {
            lastSave = now;
            try { File.WriteAllText(FilePath, Json.Write(lg)); } catch (Exception e) { Log.Write("battery: " + e.Message); }
        }
    }

    /// <summary>Design capacity and cycles: come from the battery driver (read now and then; they change slowly).</summary>
    static void Static()
    {
        if ((DateTime.Now - lastStatic).TotalMinutes < 10) return;
        lastStatic = DateTime.Now;
        var cls = new Guid("72631E54-78A4-11D0-BCF7-00AA00B7B32A"); // GUID_DEVCLASS_BATTERY
        IntPtr set = SetupDiGetClassDevsW(ref cls, IntPtr.Zero, IntPtr.Zero, 0x2 | 0x10 /*PRESENT | DEVICEINTERFACE*/);
        if (set == new IntPtr(-1)) return;
        try
        {
            int sumDesign = 0, maxCycles = 0;
            for (uint i = 0; i < 4; i++)
            {
                var did = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref cls, i, ref did)) break;
                SetupDiGetDeviceInterfaceDetailW(set, ref did, IntPtr.Zero, 0, out uint need, IntPtr.Zero);
                if (need == 0 || need > 4096) continue;
                IntPtr buf = Marshal.AllocHGlobal((int)need);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6); // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref did, buf, need, out _, IntPtr.Zero)) continue;
                    string? path = Marshal.PtrToStringUni(buf + 4);
                    if (string.IsNullOrEmpty(path)) continue;
                    IntPtr dev = CreateFileW(path!, 0x80000000 | 0x40000000 /*GENERIC_READ | WRITE*/, 3, IntPtr.Zero, 3 /*OPEN_EXISTING*/, 0x80, IntPtr.Zero);
                    if (dev == new IntPtr(-1)) continue;
                    try
                    {
                        uint wait = 0;
                        if (!DeviceIoControl(dev, 0x294040 /*IOCTL_BATTERY_QUERY_TAG*/, ref wait, 4, out uint tag, 4, out _, IntPtr.Zero) || tag == 0) continue;
                        var q = new BATTERY_QUERY_INFORMATION { BatteryTag = tag, InformationLevel = 0 /*BatteryInformation*/ };
                        var info = new byte[36];
                        if (!DeviceIoControl(dev, 0x294044 /*IOCTL_BATTERY_QUERY_INFORMATION*/, ref q, (uint)Marshal.SizeOf<BATTERY_QUERY_INFORMATION>(), info, 36, out uint got, IntPtr.Zero) || got < 36) continue;
                        uint caps = BitConverter.ToUInt32(info, 0);
                        if ((caps & 0x40000000) != 0) continue; // capacity in relative units: can't be shown in Wh
                        int d = (int)Math.Min(int.MaxValue, BitConverter.ToUInt32(info, 12)), cy = (int)Math.Min(100000, BitConverter.ToUInt32(info, 32));
                        if (d > 0 && d < 1000000) sumDesign += d;
                        maxCycles = Math.Max(maxCycles, cy);
                    }
                    finally { CloseHandle(dev); }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            design = sumDesign; cycles = maxCycles;
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    /// <summary>Design check only: shows the panel with sample data on a PC without a battery. Stays off.</summary>
    public const bool Demo = false;

    static State Sample24()
    {
        var r = new State { Percent = 82, OnAc = true, Charging = true, FullMWh = 91200, DesignMWh = 96000, Cycles = 212, RateMW = 45200, SecondsToFull = 25 * 60, IsDemo = true,
            ScreenMinutes = 12 * 60 + 9, Used = 63, SleepHours = 7.3, SleepDrop = 3 };
        double[] lv = { 1, 1, .95, .88, .8, .66, .63, .5, .44, .46, .48, .51, .54, .57, .6, .63, .66, .69, .72, .76, .8, .82, .82, .82 };
        for (int i = 0; i < 24; i++) { r.Level[i] = lv[i]; r.Plugged[i] = i < 2 || i >= 9; r.ScreenOn[i] = i < 9 ? 1 : i < 19 ? 0.1 : 0.8; }
        return r;
    }

    /// <summary>Current state + last 24 hours, or null if the computer has no battery.</summary>
    public static State? Read()
    {
        if (!Live(out var st)) return Demo ? Sample24() : null;
        try { Static(); } catch (Exception e) { Log.Write("battery: " + e.Message); }
        var r = new State
        {
            Percent = Pct(st), OnAc = st.AcOnLine != 0, Charging = st.Charging != 0,
            FullMWh = st.MaxCapacity > 0 && st.MaxCapacity < 1000000 ? (int)st.MaxCapacity : 0, DesignMWh = design, Cycles = cycles,
            RateMW = Math.Abs(st.Rate) < 500000 ? st.Rate : 0,
        };
        if (!r.OnAc && st.EstimatedTime > 0 && st.EstimatedTime < 200 * 3600) r.SecondsLeft = (int)st.EstimatedTime;
        if (r.Charging && r.RateMW > 500 && st.MaxCapacity > st.RemainingCapacity)
            r.SecondsToFull = (int)((st.MaxCapacity - st.RemainingCapacity) * 3600.0 / r.RateMW);
        var lg = Log_;
        long now = DateTime.Now.Ticks / TimeSpan.TicksPerHour;
        double used = 0;
        for (int i = 0; i < 24; i++)
        {
            long hour = now - 23 + i;
            var h = lg.Hours.FirstOrDefault(x => x.Hour == hour);
            r.Level[i] = h == null || h.N == 0 ? -1 : h.Sum / h.N / 100.0;
            if (h == null || h.N == 0) continue;
            r.Plugged[i] = h.Ac * 2 >= h.N;
            r.ScreenOn[i] = Compat.Clamp(h.Screen / 60.0, 0, 1);
            r.ScreenMinutes += Math.Min(60, h.Screen);
            used += h.Used;
        }
        r.Used = (int)Math.Round(used);
        r.SleepHours = lg.SleepHours; r.SleepDrop = lg.SleepDrop;
        return r;
    }
}
