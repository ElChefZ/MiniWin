using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MiniWin;

/// <summary>
/// General computer readings for the panel (desktop PC): processor, graphics card, memory, disks.
/// Only what Windows and the graphics driver provide without installing anything; CPU temperature
/// and fan speeds need a driver of their own (like HWMonitor's), so they don't show.
/// </summary>
public static class Hardware
{
    public sealed class State
    {
        public string CpuName = ""; public int Cores, Threads;
        public string GpuName = "";
        public double GpuLoad = -1;              // 0–1, −1 = not reported
        public int GpuTemp = -1, GpuWatts = -1, GpuFan = -1;
        public long VramUsed, VramTotal;         // bytes, 0 = not reported
        public long MemUsed, MemTotal;
        public List<(string name, long used, long total)> Disks = new();
        public TimeSpan Uptime;
    }

    // ---------- memory, processor, uptime

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint length);

    static string cpuName = "", gpuName = ""; static int cores; static long vramTotal; static bool staticDone;
    static List<(string, long, long)> disks = new(); static DateTime disksAt = DateTime.MinValue;

    static void Static()
    {
        if (staticDone) return;
        staticDone = true;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            cpuName = Clean(k?.GetValue("ProcessorNameString") as string ?? "");
        }
        catch { }
        try
        {
            // physical cores: one "core" entry per core in the Windows list
            uint len = 0;
            GetLogicalProcessorInformation(IntPtr.Zero, ref len);
            if (len > 0 && len < 1 << 20)
            {
                IntPtr buf = Marshal.AllocHGlobal((int)len);
                try
                {
                    if (GetLogicalProcessorInformation(buf, ref len))
                    {
                        int size = IntPtr.Size == 8 ? 32 : 24;
                        for (int off = 0; off + size <= len; off += size)
                            if (Marshal.ReadInt32(buf, off + IntPtr.Size) == 0 /*RelationProcessorCore*/) cores++;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        catch { }
        try
        {
            // graphics card: the one with the most memory among those registered (ignores virtual adapters)
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls != null)
                foreach (string sub in cls.GetSubKeyNames())
                {
                    if (sub.Length != 4) continue;
                    try
                    {
                        using var a = cls.OpenSubKey(sub);
                        string name = a?.GetValue("DriverDesc") as string ?? "";
                        if (name.Length == 0) continue;
                        object? q = a!.GetValue("HardwareInformation.qwMemorySize");
                        long mem = q is long l ? l : q is byte[] b && b.Length >= 8 ? BitConverter.ToInt64(b, 0) : 0;
                        if (mem == 0 && a.GetValue("HardwareInformation.MemorySize") is object m32)
                            mem = m32 is int i ? (uint)i : m32 is byte[] b4 && b4.Length >= 4 ? BitConverter.ToUInt32(b4, 0) : 0;
                        if (gpuName.Length == 0 || mem > vramTotal) { gpuName = Clean(name); vramTotal = mem; }
                    }
                    catch { }
                }
        }
        catch { }
    }

    static string Clean(string name)
    {
        foreach (string cut in new[] { "(R)", "(TM)", "(tm)", "CPU ", "Processor", "with Radeon Graphics" }) name = name.Replace(cut, "");
        int at = name.IndexOf(" @", StringComparison.Ordinal);
        if (at > 0) name = name.Substring(0, at);
        return string.Join(" ", name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
    }

    // ---------- NVIDIA graphics card (nvml.dll ships with the driver)

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct NvUtil { public uint Gpu, Memory; }
    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct NvMem { public ulong Total, Free, Used; }
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlInit_v2();
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvUtil util);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvMem mem);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);

    static int nv; // 0 = not tried yet · 1 = working · −1 = not available
    static IntPtr nvDev;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);

    /// <summary>Loads the NVIDIA driver's nvml.dll only from known places (System32 or the NVSMI folder), by full path.</summary>
    static bool LoadNvml()
    {
        string[] places =
        {
            Path.Combine(Environment.SystemDirectory, "nvml.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvml.dll"),
        };
        foreach (string f in places)
            if (File.Exists(f) && LoadLibraryExW(f, IntPtr.Zero, 0x100 /*LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR*/ | 0x800 /*SEARCH_SYSTEM32*/) != IntPtr.Zero) return true;
        return false;
    }

    static bool Nvidia(State r)
    {
        if (nv < 0) return false;
        try
        {
            if (nv == 0)
            {
                nv = -1;
                if (!LoadNvml()) return false; // no NVIDIA driver (or not where expected): use the Windows counters
                if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out nvDev) != 0) return false;
                nv = 1;
            }
            if (nvmlDeviceGetUtilizationRates(nvDev, out var u) == 0) r.GpuLoad = Compat.Clamp(u.Gpu / 100.0, 0, 1);
            if (nvmlDeviceGetTemperature(nvDev, 0, out uint t) == 0 && t > 0 && t < 150) r.GpuTemp = (int)t;
            if (nvmlDeviceGetMemoryInfo(nvDev, out var m) == 0 && m.Total > 0) { r.VramUsed = (long)m.Used; r.VramTotal = (long)m.Total; }
            if (nvmlDeviceGetPowerUsage(nvDev, out uint mw) == 0 && mw > 0 && mw < 2000000) r.GpuWatts = (int)(mw / 1000);
            if (nvmlDeviceGetFanSpeed(nvDev, out uint f) == 0 && f <= 100) r.GpuFan = (int)f;
            return r.GpuLoad >= 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { nv = -1; return false; }
    }

    // ---------- any graphics card: Windows performance counters (the same as Task Manager's)

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);

    static int pdh; static IntPtr pdhQuery, pdhLoad, pdhMem;

    static List<(string name, double value)> Values(IntPtr counter)
    {
        var res = new List<(string, double)>();
        uint size = 0;
        int rc = PdhGetFormattedCounterArrayW(counter, 0x200 /*PDH_FMT_DOUBLE*/, ref size, out uint count, IntPtr.Zero);
        if (rc != unchecked((int)0x800007D2) /*PDH_MORE_DATA*/ || size == 0 || size > 8 << 20) return res;
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out count, buf) != 0) return res;
            for (int i = 0; i < count; i++)
            {
                IntPtr item = buf + i * 24; // name (pointer) · status · value
                if (Marshal.ReadInt32(item, 8) != 0 && Marshal.ReadInt32(item, 8) != 1 /*novos dados*/) continue;
                string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "";
                res.Add((name, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return res;
    }

    static void Counters(State r)
    {
        if (pdh < 0) return;
        try
        {
            if (pdh == 0)
            {
                pdh = -1;
                if (PdhOpenQueryW(null, IntPtr.Zero, out pdhQuery) != 0) return;
                if (PdhAddEnglishCounterW(pdhQuery, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out pdhLoad) != 0) return;
                // VRAM is optional: without this counter only the GPU load is read
                if (PdhAddEnglishCounterW(pdhQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out pdhMem) != 0)
                {
                    pdhMem = IntPtr.Zero;
                    Log.Write("gpu: VRAM counter not available");
                }
                PdhCollectQueryData(pdhQuery); // the first reading only sets the starting point
                pdh = 1;
                return;
            }
            if (PdhCollectQueryData(pdhQuery) != 0) return;
            // usage = the busiest kind of work (3D, video, copy…), adding up all programs
            var byType = new Dictionary<string, double>();
            foreach (var (name, value) in Values(pdhLoad))
            {
                int at = name.IndexOf("engtype_", StringComparison.Ordinal);
                string type = at >= 0 ? name.Substring(at) : "";
                byType[type] = (byType.TryGetValue(type, out double v) ? v : 0) + value;
            }
            if (byType.Count > 0) r.GpuLoad = Compat.Clamp(byType.Values.Max() / 100.0, 0, 1);
            if (pdhMem != IntPtr.Zero && r.VramTotal > 0)
            {
                var mem = Values(pdhMem);
                if (mem.Count > 0) r.VramUsed = (long)Math.Min(r.VramTotal, mem.Max(m => m.value));
            }
        }
        catch (Exception e) { pdh = -1; Log.Write("gpu: " + e.Message); }
    }

    // ---------- reading

    public static State Read()
    {
        Static();
        var r = new State { CpuName = cpuName, Cores = cores, Threads = Environment.ProcessorCount, GpuName = gpuName, VramTotal = vramTotal };
        var m = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref m)) { r.MemTotal = (long)m.TotalPhys; r.MemUsed = (long)(m.TotalPhys - m.AvailPhys); }
        if (!Nvidia(r)) Counters(r);
        if ((DateTime.Now - disksAt).TotalSeconds > 15)
        {
            disksAt = DateTime.Now;
            var list = new List<(string, long, long)>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0) list.Add((d.Name.TrimEnd('\\'), d.TotalSize - d.TotalFreeSpace, d.TotalSize)); }
                    catch { }
                }
            }
            catch { }
            disks = list;
        }
        r.Disks = disks;
        r.Uptime = TimeSpan.FromMilliseconds(GetTickCount64());
        return r;
    }
}
