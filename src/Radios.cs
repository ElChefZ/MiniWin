using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MiniWin;

/// <summary>
/// Turns the Wi-Fi and Bluetooth radios on/off through Windows' radio API (the same as airplane mode),
/// and lists the paired Bluetooth devices. The API is Windows 10/11 and is called through reflection,
/// so the project still has no dependencies; if it doesn't exist, the buttons simply don't show.
/// </summary>
public static class Radios
{
    /// <summary>-1 = the PC doesn't have this radio (or it hasn't been read yet) · 0 = off · 1 = on.</summary>
    public static volatile int Wifi = -1, Bluetooth = -1;

    const int KindWifi = 1, KindBluetooth = 3;
    static readonly Queue<(int kind, bool on)> sets = new();
    static volatile bool wantRead;
    static readonly AutoResetEvent wake = new(false);
    static Thread? worker;
    static Type? radioT, stateT, accessT;
    static MethodInfo? asTask;
    static bool broken;

    public static void Refresh() { wantRead = true; Kick(); }

    public static void Set(bool bluetooth, bool on)
    {
        lock (sets) sets.Enqueue((bluetooth ? KindBluetooth : KindWifi, on));
        if (bluetooth) Bluetooth = on ? 1 : 0; else Wifi = on ? 1 : 0; // show it right away; the next reading confirms
        Kick();
    }

    static void Kick()
    {
        if (worker == null)
        {
            worker = new Thread(Loop) { IsBackground = true };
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
                    (int kind, bool on) job = default; bool has = false;
                    lock (sets) if (sets.Count > 0) { job = sets.Dequeue(); has = true; }
                    if (has) { if (Init()) Apply(job.kind, job.on); wantRead = true; continue; }
                    if (wantRead) { wantRead = false; if (Init()) Read(); continue; }
                }
                catch (Exception e) { Log.Write("radios: " + (e.InnerException ?? e).Message); }
                break;
            }
        }
    }

    static bool Init()
    {
        if (broken) return false;
        if (radioT != null) return true;
        try
        {
            const string A = ", Windows.System.Devices, ContentType=WindowsRuntime";
            radioT = Type.GetType("Windows.Devices.Radios.Radio" + A, true)!;
            stateT = Type.GetType("Windows.Devices.Radios.RadioState" + A, true)!;
            accessT = Type.GetType("Windows.Devices.Radios.RadioAccessStatus" + A, true)!;
            var ext = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true)!;
            asTask = ext.GetMethods().First(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            Await(radioT.GetMethod("RequestAccessAsync")!.Invoke(null, null), accessT);
            return true;
        }
        catch (Exception e)
        {
            Log.Write("radios: unavailable (" + (e.InnerException ?? e).Message + ")");
            broken = true; radioT = null;
            return false;
        }
    }

    /// <summary>Waits for a Windows async operation to finish (at most 8 s) and returns the result.</summary>
    static object? Await(object? operation, Type result)
    {
        var task = (Task)asTask!.MakeGenericMethod(result).Invoke(null, new[] { operation })!;
        if (!task.Wait(8000)) throw new TimeoutException();
        return task.GetType().GetProperty("Result")!.GetValue(task);
    }

    static List<object> All()
    {
        var res = new List<object>();
        object? list = Await(radioT!.GetMethod("GetRadiosAsync")!.Invoke(null, null), typeof(IReadOnlyList<>).MakeGenericType(radioT));
        if (list is IEnumerable en) foreach (object? r in en) if (r != null) res.Add(r);
        return res;
    }

    static int Prop(object radio, string name) => Convert.ToInt32(radioT!.GetProperty(name)!.GetValue(radio));

    static void Read()
    {
        int w = -1, b = -1;
        foreach (var r in All())
        {
            int kind = Prop(r, "Kind"), on = Prop(r, "State") == 1 ? 1 : 0;
            if (kind == KindWifi) w = Math.Max(w, on);
            else if (kind == KindBluetooth) b = Math.Max(b, on);
        }
        lock (sets) if (sets.Count > 0) return; // there's a newer request queued: don't overwrite
        Wifi = w; Bluetooth = b;
    }

    static void Apply(int kind, bool on)
    {
        foreach (var r in All())
            if (Prop(r, "Kind") == kind)
                Await(radioT!.GetMethod("SetStateAsync")!.Invoke(r, new[] { Enum.ToObject(stateT!, on ? 1 : 2) }), accessT!);
    }

    // ---------------------------------------------------------------- paired Bluetooth devices

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct SEARCH_PARAMS
    {
        public int Size, ReturnAuthenticated, ReturnRemembered, ReturnUnknown, ReturnConnected, IssueInquiry;
        public byte TimeoutMultiplier;
        public IntPtr Radio;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVICE_INFO
    {
        public int Size;
        public long Address;
        public uint ClassOfDevice;
        public int Connected, Remembered, Authenticated;
        public long LastSeen1, LastSeen2, LastUsed1, LastUsed2; // two SYSTEMTIMEs (16 bytes each)
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string Name;
    }

    [DllImport("bthprops.cpl", SetLastError = true)] static extern IntPtr BluetoothFindFirstDevice(ref SEARCH_PARAMS p, ref DEVICE_INFO info);
    [DllImport("bthprops.cpl", SetLastError = true)] static extern bool BluetoothFindNextDevice(IntPtr find, ref DEVICE_INFO info);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindDeviceClose(IntPtr find);

    [DllImport("bthprops.cpl")] static extern uint BluetoothAuthenticateDeviceEx(IntPtr parent, IntPtr radio, ref DEVICE_INFO info, IntPtr oob, int requirement);

    /// <summary>Nearby devices not paired yet (result of the last scan).</summary>
    public static volatile List<(string name, long address)> Nearby = new();
    public static volatile bool Scanning;
    static long scannedAt;

    /// <summary>Looks for nearby devices in the background (takes about 5 s). At most one scan every 15 s.</summary>
    public static void Scan()
    {
        if (Scanning || (scannedAt != 0 && Compat.Tick - scannedAt < 15000)) return;
        Scanning = true;
        var t = new Thread(() =>
        {
            var found = new List<(string name, long address)>();
            try
            {
                var p = new SEARCH_PARAMS { Size = Marshal.SizeOf<SEARCH_PARAMS>(), ReturnUnknown = 1, ReturnConnected = 1, ReturnRemembered = 1, ReturnAuthenticated = 1, IssueInquiry = 1, TimeoutMultiplier = 4 };
                var info = new DEVICE_INFO { Size = Marshal.SizeOf<DEVICE_INFO>(), Name = "" };
                IntPtr h = BluetoothFindFirstDevice(ref p, ref info);
                if (h != IntPtr.Zero)
                {
                    try
                    {
                        int guard = 0;
                        do
                        {
                            string name = (info.Name ?? "").Trim();
                            if (name.Length > 0 && info.Authenticated == 0 && info.Remembered == 0 && !found.Any(x => x.address == info.Address)) found.Add((name, info.Address));
                            info.Size = Marshal.SizeOf<DEVICE_INFO>();
                        }
                        while (++guard < 64 && BluetoothFindNextDevice(h, ref info));
                    }
                    finally { BluetoothFindDeviceClose(h); }
                }
            }
            catch (Exception e) { Log.Write("bluetooth: " + e.Message); }
            Nearby = found.OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase).ToList();
            scannedAt = Compat.Tick; Scanning = false;
        }) { IsBackground = true };
        t.Start();
    }

    /// <summary>Asks Windows to pair with the device; the confirmation (code, accept) shows on Windows' own screen.</summary>
    public static void Pair(long address)
    {
        var t = new Thread(() =>
        {
            try
            {
                var info = new DEVICE_INFO { Size = Marshal.SizeOf<DEVICE_INFO>(), Address = address, Name = "" };
                uint rc = BluetoothAuthenticateDeviceEx(IntPtr.Zero, IntPtr.Zero, ref info, IntPtr.Zero, 4 /*MITMProtectionNotRequiredGeneralBonding*/);
                if (rc != 0) Log.Write("bluetooth: pairing failed (" + rc + ")");
            }
            catch (Exception e) { Log.Write("bluetooth: " + e.Message); }
            scannedAt = 0;
        }) { IsBackground = true };
        t.Start();
    }

    /// <summary>Devices already paired (without looking for new ones): connected ones first.</summary>
    public static List<(string name, bool connected)> Devices()
    {
        var res = new List<(string name, bool connected)>();
        try
        {
            var p = new SEARCH_PARAMS { Size = Marshal.SizeOf<SEARCH_PARAMS>(), ReturnAuthenticated = 1, ReturnRemembered = 1, ReturnConnected = 1 };
            var info = new DEVICE_INFO { Size = Marshal.SizeOf<DEVICE_INFO>(), Name = "" };
            IntPtr h = BluetoothFindFirstDevice(ref p, ref info);
            if (h == IntPtr.Zero) return res;
            try
            {
                int guard = 0;
                do
                {
                    string name = (info.Name ?? "").Trim();
                    if (name.Length > 0 && !res.Any(x => x.name == name)) res.Add((name, info.Connected != 0));
                    info.Size = Marshal.SizeOf<DEVICE_INFO>();
                }
                while (++guard < 64 && BluetoothFindNextDevice(h, ref info));
            }
            finally { BluetoothFindDeviceClose(h); }
        }
        catch (Exception e) { Log.Write("bluetooth: " + e.Message); }
        return res.OrderByDescending(x => x.connected).ThenBy(x => x.name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
