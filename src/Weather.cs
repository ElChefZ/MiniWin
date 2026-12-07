using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;

namespace MiniWin;

/// <summary>
/// Current weather in the panel (same idea as CleanWinVista's weather widget): Open-Meteo, no key and no account.
/// It only uses the internet after the user turns it on (city or Windows location):
/// HTTPS only, no redirects, short timeout, and the log keeps only the host that was queried.
/// </summary>
public static class Weather
{
    /// <summary>"12°" (empty while there is no data).</summary>
    public static volatile string Text = "";
    /// <summary>"City: 12° · clear sky · 15° / 8°".</summary>
    public static volatile string Tip = "";
    /// <summary>WMO code of the current weather (-1 = no data).</summary>
    public static volatile int Code = -1;

    static string city = "";
    static bool fahrenheit;
    static long fetchedAt;
    static volatile bool loading;

    /// <summary>Called by the panel: fetches again if the city changed or the data is older than 30 min. With no city, does nothing.</summary>
    public static void Update(string? wanted, bool useFahrenheit)
    {
        string w = (wanted ?? "").Trim();
        if (w.Length == 0) { Text = ""; Tip = ""; Code = -1; city = ""; fetchedAt = 0; return; }
        if (loading) return;
        if (w == city && useFahrenheit == fahrenheit && fetchedAt != 0 && Compat.Tick - fetchedAt < 30 * 60 * 1000) return;
        loading = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { Load(w, useFahrenheit); }
            catch (Exception e) { Log.Write("weather: " + e.GetType().Name); fetchedAt = Compat.Tick - 25 * 60 * 1000; } // try again in 5 min
            finally { city = w; fahrenheit = useFahrenheit; loading = false; }
        });
    }

    static void Load(string name, bool useF)
    {
        fetchedAt = Compat.Tick;
        double lat, lon; string place;
        if (name == Auto)
        {
            // Windows' own location (needs Location turned on in Settings); nothing is sent to find out where you are
            var here = Locate();
            if (here == null) { Text = "?"; Tip = L.T("Clima: sem localização — clique e digite a cidade"); Code = -1; return; }
            (lat, lon) = here.Value; place = L.T("Local atual");
        }
        else
        {
            string lang = L.Lang == "pt" ? "pt" : L.Lang == "es" ? "es" : "en";
            string? geo = Get("https://geocoding-api.open-meteo.com/v1/search?count=1&language=" + lang + "&name=" + Uri.EscapeDataString(name));
            if (geo == null) { fetchedAt = Compat.Tick - 25 * 60 * 1000; return; }
            var first = (List(Dict(Json.Read<Dictionary<string, object>>(geo), "results")) is { Count: > 0 } rs ? rs[0] : null) as IDictionary<string, object>;
            if (first == null) { Text = "?"; Tip = name + ": ?"; Code = -1; return; } // city not found
            lat = Num(first, "latitude"); lon = Num(first, "longitude");
            place = first.TryGetValue("name", out var pn) && pn is string ps && ps.Length > 0 ? ps : name;
        }
        string url = string.Format(CultureInfo.InvariantCulture,
            "https://api.open-meteo.com/v1/forecast?latitude={0:0.##}&longitude={1:0.##}&current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1{2}",
            lat, lon, useF ? "&temperature_unit=fahrenheit" : "");
        string? json = Get(url);
        if (json == null) { fetchedAt = Compat.Tick - 25 * 60 * 1000; return; }
        var root = Json.Read<Dictionary<string, object>>(json);
        var cur = Dict(root, "current") as IDictionary<string, object>;
        if (cur == null) return;
        double temp = Num(cur, "temperature_2m");
        int code = (int)Num(cur, "weather_code");
        string range = "";
        if (Dict(root, "daily") is IDictionary<string, object> daily && List(Dict(daily, "temperature_2m_max")) is { Count: > 0 } mx && List(Dict(daily, "temperature_2m_min")) is { Count: > 0 } mn)
            range = "   ·   " + Round(mx[0]) + "° / " + Round(mn[0]) + "°";
        Code = code;
        Text = Round(temp) + "°";
        Tip = place + ": " + Round(temp) + "°   ·   " + L.T(Describe(code)) + range;
    }

    /// <summary>WeatherCity value that means "use the Windows location".</summary>
    public const string Auto = "auto";

    /// <summary>true = the automatic location failed (the panel then asks for the city).</summary>
    public static bool NoLocation => Text == "?" && city == Auto;

    /// <summary>Latitude/longitude from Windows' location service (System.Device, which ships with .NET Framework); null if it is off.</summary>
    static (double lat, double lon)? Locate()
    {
        try
        {
            var asm = Assembly.Load("System.Device, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
            var wt = asm.GetType("System.Device.Location.GeoCoordinateWatcher", true)!;
            object watcher = Activator.CreateInstance(wt)!;
            try
            {
                wt.GetMethod("TryStart", new[] { typeof(bool), typeof(TimeSpan) })!.Invoke(watcher, new object[] { true, TimeSpan.FromSeconds(6) });
                for (int i = 0; i < 20; i++)
                {
                    object? pos = wt.GetProperty("Position")!.GetValue(watcher);
                    object? loc = pos?.GetType().GetProperty("Location")!.GetValue(pos);
                    if (loc != null && !(bool)loc.GetType().GetProperty("IsUnknown")!.GetValue(loc)!)
                        return ((double)loc.GetType().GetProperty("Latitude")!.GetValue(loc)!, (double)loc.GetType().GetProperty("Longitude")!.GetValue(loc)!);
                    Thread.Sleep(300);
                }
            }
            finally { (watcher as IDisposable)?.Dispose(); }
        }
        catch (Exception e) { Log.Write("weather: location unavailable (" + (e.InnerException ?? e).GetType().Name + ")"); }
        return null;
    }

    /// <summary>WMO codes used by Open-Meteo (same table as CleanWinVista's).</summary>
    static string Describe(int code) => code switch
    {
        0 => "céu limpo",
        1 or 2 => "poucas nuvens",
        3 => "nublado",
        45 or 48 => "neblina",
        >= 51 and <= 57 => "garoa",
        (>= 61 and <= 67) or (>= 80 and <= 82) => "chuva",
        (>= 71 and <= 77) or 85 or 86 => "neve",
        >= 95 => "tempestade",
        _ => "—",
    };

    /// <summary>true = clear or nearly clear sky (sun icon); otherwise, cloud.</summary>
    public static bool Sunny => Code is 0 or 1;

    static object? Dict(object? o, string key) => o is IDictionary<string, object> d && d.TryGetValue(key, out var v) ? v : null;
    static IList? List(object? o) => o as IList;
    static double Num(IDictionary<string, object> d, string key) => d.TryGetValue(key, out var v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0;
    static string Round(object? v) => Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture)).ToString("0", CultureInfo.InvariantCulture);
    static string Round(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

    /// <summary>The same safe GET, for other parts of the app (update check).</summary>
    public static string? Fetch(string url) => Get(url);

    /// <summary>Text GET: HTTPS only, no redirects, up to 12 s and 1 MB. The log keeps only the host and the response code.</summary>
    static string? Get(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        try
        {
            var req = (HttpWebRequest)WebRequest.Create(uri);
            req.Method = "GET"; req.Timeout = 12000; req.ReadWriteTimeout = 12000; req.AllowAutoRedirect = false;
            req.UserAgent = "MiniWin/" + Program.Version;
            using var res = (HttpWebResponse)req.GetResponse();
            Log.Write("network: " + uri.Host + " -> " + (int)res.StatusCode);
            if (res.StatusCode != HttpStatusCode.OK || res.ContentLength > 1024 * 1024) return null;
            using var stream = res.GetResponseStream();
            if (stream == null) return null;
            using var sr = new StreamReader(stream, Encoding.UTF8);
            var buf = new char[8192]; var sb = new StringBuilder();
            int n;
            while ((n = sr.Read(buf, 0, buf.Length)) > 0) { sb.Append(buf, 0, n); if (sb.Length > 1024 * 1024) return null; }
            return sb.ToString();
        }
        catch (Exception e) when (e is WebException or IOException or InvalidOperationException or NotSupportedException)
        {
            Log.Write("network: " + uri.Host + " failed (" + e.GetType().Name + ")");
            return null;
        }
    }
}
