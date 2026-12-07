using System;
using System.Collections.Generic;
using System.Threading;

namespace MiniWin;

/// <summary>
/// MiniWin updates. Once a day asks GitHub for the latest published version (api.github.com, HTTPS,
/// sending nothing but the request) and compares it with the installed one. When the user clicks the notice, it downloads the
/// release installer (only from this repository, over HTTPS), checks the SHA-256 GitHub publishes and installs silently;
/// with no published SHA-256 it doesn't install: it opens the release page in the browser.
/// </summary>
public static class Updates
{
    public const string Repo = "ElChefZ/MiniWin";
    public static string ReleasesPage => "https://github.com/" + Repo + "/releases/latest";

    /// <summary>New version available (e.g. "0.24"), or null.</summary>
    public static volatile string? Latest;
    public static volatile string Page = ReleasesPage;

    /// <summary>Called (on another thread) when a new version is found.</summary>
    public static Action<string>? Found;

    // release installer: address and SHA-256 published by GitHub (null = no safe way to install)
    static volatile string? assetUrl, assetSha, assetName;
    /// <summary>Installer downloaded and checked, ready to run (null until then).</summary>
    public static volatile string? Ready;
    /// <summary>0 idle · 1 downloading · 2 ready · −1 failed</summary>
    public static volatile int State;
    public static bool CanInstall => assetUrl != null && assetSha != null;

    static long lastCheck;
    static int running;

    /// <summary>Checks in the background, at most once every 24 hours.</summary>
    public static void Check(bool enabled)
    {
        if (!enabled) { Latest = null; return; }
        if (lastCheck != 0 && Compat.Tick - lastCheck < 24L * 3600 * 1000) return;
        if (Interlocked.Exchange(ref running, 1) == 1) return;
        lastCheck = Compat.Tick;
        new Thread(() =>
        {
            try
            {
                string? text = Weather.Fetch("https://api.github.com/repos/" + Repo + "/releases/latest");
                if (text == null) return;
                var d = Json.Read<Dictionary<string, object>>(text);
                if (d == null) return;
                if (d.TryGetValue("draft", out var dr) && dr is bool b1 && b1) return;
                if (d.TryGetValue("prerelease", out var pr) && pr is bool b2 && b2) return;
                string tag = (d.TryGetValue("tag_name", out var t) ? t as string : null) ?? "";
                string ver = tag.TrimStart('v', 'V').Trim();
                if (!System.Text.RegularExpressions.Regex.IsMatch(ver, @"^\d{1,4}(\.\d{1,4}){0,3}$") || !Newer(ver, Program.Version)) return; // only "0.24", "1.2.3"…
                // only accept this repository's own page
                string url = d.TryGetValue("html_url", out var u) ? u as string ?? "" : "";
                Page = url.StartsWith("https://github.com/" + Repo + "/", StringComparison.OrdinalIgnoreCase) ? url : ReleasesPage;
                // installer: "MiniWin-Setup-<version>.exe", from this repository, with a SHA-256 published by GitHub
                assetUrl = assetSha = assetName = null;
                if (d.TryGetValue("assets", out var al) && al is System.Collections.IEnumerable list)
                    foreach (var o in list)
                    {
                        if (o is not Dictionary<string, object> a) continue;
                        string name = a.TryGetValue("name", out var n) ? n as string ?? "" : "";
                        string dl = a.TryGetValue("browser_download_url", out var bu) ? bu as string ?? "" : "";
                        string dg = a.TryGetValue("digest", out var dgo) ? dgo as string ?? "" : "";
                        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^MiniWin-Setup-[0-9.]+\.exe$")) continue;
                        if (!dl.StartsWith("https://github.com/" + Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!System.Text.RegularExpressions.Regex.IsMatch(dg, @"^sha256:[0-9a-fA-F]{64}$")) continue;
                        assetUrl = dl; assetSha = dg.Substring(7).ToLowerInvariant(); assetName = name;
                        break;
                    }
                bool first = Latest != ver;
                Latest = ver;
                if (first) Found?.Invoke(ver);
            }
            catch (Exception e) { Log.Write("update: " + e.Message); }
            finally { Interlocked.Exchange(ref running, 0); }
        }) { IsBackground = true, Name = "update" }.Start();
    }

    // only these servers may deliver the file (GitHub redirects the download to its storage)
    static readonly string[] Hosts = { "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com" };

    /// <summary>Downloads and checks the installer in the background. When done, <see cref="State"/> becomes 2 (ready) or −1 (failed).</summary>
    public static void Download()
    {
        string? url = assetUrl, sha = assetSha, name = assetName;
        if (url == null || sha == null || name == null || State == 1) return;
        State = 1; Ready = null;
        new Thread(() =>
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MiniWin-update");
            string file = System.IO.Path.Combine(dir, name);
            try
            {
                System.IO.Directory.CreateDirectory(dir);
                if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
                var uri = new Uri(url);
                for (int hop = 0; ; hop++)
                {
                    if (hop > 5 || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)
                        || Array.IndexOf(Hosts, uri.Host.ToLowerInvariant()) < 0) throw new InvalidOperationException("host not allowed: " + uri.Host);
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(uri);
                    req.Method = "GET"; req.Timeout = 30000; req.ReadWriteTimeout = 30000; req.AllowAutoRedirect = false;
                    req.UserAgent = "MiniWin/" + Program.Version;
                    using var res = (System.Net.HttpWebResponse)req.GetResponse();
                    int code = (int)res.StatusCode;
                    if (code is 301 or 302 or 303 or 307 or 308)
                    {
                        string? loc = res.Headers["Location"];
                        if (string.IsNullOrEmpty(loc)) throw new InvalidOperationException("redirect without a target");
                        uri = new Uri(uri, loc);
                        continue;
                    }
                    if (code != 200) throw new InvalidOperationException("response " + code);
                    Log.Write("update: downloading from " + uri.Host);
                    using var src = res.GetResponseStream() ?? throw new InvalidOperationException("no content");
                    using var sha256 = System.Security.Cryptography.SHA256.Create();
                    using (var dst = new System.IO.FileStream(file, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write))
                    {
                        var buf = new byte[81920]; long total = 0; int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += n;
                            if (total > 50L * 1024 * 1024) throw new InvalidOperationException("file too large");
                            sha256.TransformBlock(buf, 0, n, null, 0);
                            dst.Write(buf, 0, n);
                        }
                        sha256.TransformFinalBlock(buf, 0, 0);
                    }
                    string got = BitConverter.ToString(sha256.Hash!).Replace("-", "").ToLowerInvariant();
                    if (got != sha) throw new InvalidOperationException("SHA-256 does not match");
                    break;
                }
                Ready = file; State = 2;
            }
            catch (Exception e)
            {
                Log.Write("update: " + e.Message);
                try { if (System.IO.File.Exists(file)) System.IO.File.Delete(file); } catch { }
                State = -1;
            }
        }) { IsBackground = true, Name = "update-download" }.Start();
    }

    /// <summary>"0.24" is newer than "0.23"; compares number by number (0.9 &lt; 0.10).</summary>
    public static bool Newer(string a, string b)
    {
        int[] Parts(string v)
        {
            var list = new List<int>();
            foreach (string p in v.Split('.', '-', '+'))
            {
                if (!int.TryParse(p, out int n)) break;
                list.Add(n);
            }
            return list.ToArray();
        }
        var x = Parts(a); var y = Parts(b);
        if (x.Length == 0) return false;
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            int xi = i < x.Length ? x[i] : 0, yi = i < y.Length ? y[i] : 0;
            if (xi != yi) return xi > yi;
        }
        return false;
    }
}
