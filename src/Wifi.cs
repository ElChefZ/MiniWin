using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace MiniWin;

/// <summary>
/// Wi-Fi through Windows' own service (wlanapi): lists networks, connects, disconnects and creates the profile
/// of a new network with a password. MiniWin opens no connection itself: it only asks Windows, like Windows' own panel does.
/// </summary>
public static class Wifi
{
    public sealed class Net
    {
        public string Ssid = "", Profile = "";
        public int Signal, Auth;
        public bool Secure, Connected;
        public bool Known => Profile.Length > 0;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct WLAN_CONNECTION_PARAMETERS
    {
        public int Mode;                                              // 0 = wlan_connection_mode_profile
        [MarshalAs(UnmanagedType.LPWStr)] public string Profile;
        public IntPtr Ssid, BssidList;
        public int BssType;                                           // 1 = infrastructure
        public int Flags;
    }

    const string W = "wlanapi.dll";
    [DllImport(W)] static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [DllImport(W)] static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
    [DllImport(W)] static extern uint WlanGetAvailableNetworkList(IntPtr handle, ref Guid iface, uint flags, IntPtr reserved, out IntPtr list);
    [DllImport(W)] static extern uint WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ie, IntPtr reserved);
    [DllImport(W)] static extern uint WlanConnect(IntPtr handle, ref Guid iface, ref WLAN_CONNECTION_PARAMETERS p, IntPtr reserved);
    [DllImport(W)] static extern uint WlanDisconnect(IntPtr handle, ref Guid iface, IntPtr reserved);
    [DllImport(W, CharSet = CharSet.Unicode)]
    static extern uint WlanSetProfile(IntPtr handle, ref Guid iface, uint flags, string xml, string? allUserSecurity, [MarshalAs(UnmanagedType.Bool)] bool overwrite, IntPtr reserved, out uint reason);
    [DllImport(W, CharSet = CharSet.Unicode)] static extern uint WlanDeleteProfile(IntPtr handle, ref Guid iface, string name, IntPtr reserved);
    [DllImport(W)] static extern void WlanFreeMemory(IntPtr p);

    static IntPtr handle;
    static Guid iface;
    static bool broken; // no wlanapi/service: don't try again every second

    /// <summary>New network waiting to connect: if it doesn't connect within 20 s, the just-created profile is deleted (wrong password).</summary>
    static string? pending; static long pendingAt;

    /// <summary>true when the PC has a Wi-Fi adapter and the Windows service is running.</summary>
    public static bool Ready()
    {
        if (broken) return false;
        try
        {
            if (handle == IntPtr.Zero && WlanOpenHandle(2, IntPtr.Zero, out _, out handle) != 0) { handle = IntPtr.Zero; broken = true; return false; }
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out IntPtr list) != 0 || list == IntPtr.Zero) return false;
            try
            {
                if (Marshal.ReadInt32(list, 0) <= 0) return false;
                iface = Marshal.PtrToStructure<Guid>(list + 8); // first adapter (WLAN_INTERFACE_INFO starts with the GUID)
                return true;
            }
            finally { WlanFreeMemory(list); }
        }
        catch (Exception e) { Log.Write("wifi: " + e.Message); broken = true; return false; }
    }

    /// <summary>Networks in range: the connected one first, then saved ones, then the rest by signal.</summary>
    public static List<Net> List()
    {
        var res = new Dictionary<string, Net>();
        if (!Ready()) return new();
        try
        {
            if (WlanGetAvailableNetworkList(handle, ref iface, 0, IntPtr.Zero, out IntPtr list) != 0 || list == IntPtr.Zero) return new();
            try
            {
                int n = Math.Min(Marshal.ReadInt32(list, 0), 256);
                const int Size = 628; // sizeof(WLAN_AVAILABLE_NETWORK)
                for (int i = 0; i < n; i++)
                {
                    IntPtr q = list + 8 + i * Size;
                    int len = Compat.Clamp(Marshal.ReadInt32(q, 512), 0, 32);
                    if (len == 0) continue; // hidden network
                    var raw = new byte[len];
                    Marshal.Copy(q + 516, raw, 0, len);
                    int flags = Marshal.ReadInt32(q, 620);
                    var net = new Net
                    {
                        Ssid = Encoding.UTF8.GetString(raw),
                        Profile = (flags & 2) != 0 ? Marshal.PtrToStringUni(q, 256).TrimEnd('\0').Split('\0')[0] : "",
                        Signal = Compat.Clamp(Marshal.ReadInt32(q, 604), 0, 100),
                        Secure = Marshal.ReadInt32(q, 608) != 0,
                        Auth = Marshal.ReadInt32(q, 612),
                        Connected = (flags & 1) != 0,
                    };
                    // the same network shows twice (with and without a profile): keep the connected/saved one
                    if (!res.TryGetValue(net.Ssid, out var old) || Rank(net) > Rank(old)) res[net.Ssid] = net;
                }
            }
            finally { WlanFreeMemory(list); }
        }
        catch (Exception e) { Log.Write("wifi: " + e.Message); }
        return res.Values.OrderByDescending(Rank).ThenBy(x => x.Ssid, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static int Rank(Net n) => (n.Connected ? 2000 : 0) + (n.Known ? 1000 : 0) + n.Signal;

    public static void Scan()
    {
        try { if (Ready()) WlanScan(handle, ref iface, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); }
        catch (Exception e) { Log.Write("wifi: " + e.Message); }
    }

    public static void Disconnect()
    {
        try { if (Ready()) WlanDisconnect(handle, ref iface, IntPtr.Zero); }
        catch (Exception e) { Log.Write("wifi: " + e.Message); }
    }

    /// <summary>The network needs a password and MiniWin can create its profile (WPA/WPA2/WPA3 personal).</summary>
    public static bool NeedsPassword(Net n) => !n.Known && n.Secure && n.Auth is 4 or 7 or 9;
    /// <summary>Enterprise network (802.1X) and the like: only through Windows Settings.</summary>
    public static bool Unsupported(Net n) => !n.Known && n.Secure && n.Auth is not (4 or 7 or 9);

    /// <summary>Connects. Saved network: uses its profile. New network: creates the profile (this user only) with the password.</summary>
    public static bool Connect(Net n, string? password)
    {
        try
        {
            if (!Ready()) return false;
            string profile = n.Profile;
            if (!n.Known)
            {
                string name = SecurityElement.Escape(n.Ssid) ?? "";
                string hex = string.Concat(Encoding.UTF8.GetBytes(n.Ssid).Select(b => b.ToString("X2")));
                string sec;
                if (!n.Secure) sec = "<authEncryption><authentication>open</authentication><encryption>none</encryption><useOneX>false</useOneX></authEncryption>";
                else
                {
                    if (string.IsNullOrEmpty(password)) return false;
                    string auth = n.Auth == 9 ? "WPA3SAE" : n.Auth == 4 ? "WPAPSK" : "WPA2PSK";
                    sec = "<authEncryption><authentication>" + auth + "</authentication><encryption>AES</encryption><useOneX>false</useOneX></authEncryption>"
                        + "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(password) + "</keyMaterial></sharedKey>";
                }
                string xml = "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + name + "</name>"
                    + "<SSIDConfig><SSID><hex>" + hex + "</hex><name>" + name + "</name></SSID></SSIDConfig>"
                    + "<connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security>" + sec + "</security></MSM></WLANProfile>";
                uint rc = WlanSetProfile(handle, ref iface, 2 /*profile for this user only: no admin needed*/, xml, null, true, IntPtr.Zero, out uint reason);
                if (rc != 0) { Log.Write($"wifi: profile refused ({rc}/{reason})"); return false; }
                profile = n.Ssid;
                pending = profile; pendingAt = Compat.Tick;
            }
            var p = new WLAN_CONNECTION_PARAMETERS { Mode = 0, Profile = profile, BssType = 1 };
            return WlanConnect(handle, ref iface, ref p, IntPtr.Zero) == 0;
        }
        catch (Exception e) { Log.Write("wifi: " + e.Message); return false; }
    }

    /// <summary>Called on every reading: returns the name of the new network that didn't connect (and deletes its profile), or null.</summary>
    public static string? FailedNew(List<Net> nets)
    {
        if (pending == null) return null;
        if (nets.Any(x => x.Connected && x.Ssid == pending)) { pending = null; return null; }
        if (Compat.Tick - pendingAt < 20000) return null;
        string name = pending; pending = null;
        try { if (Ready()) WlanDeleteProfile(handle, ref iface, name, IntPtr.Zero); } catch { }
        return name;
    }
}
