using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using static MiniWin.N;

namespace MiniWin;

/// <summary>
/// Music/video playing now (title and artist), read from Windows' own media control — the same one that
/// drives the media keys and the lock screen. Local reading only, through reflection (no dependencies);
/// if the app does not accept the commands, the back / play / next buttons send the keyboard media keys.
/// </summary>
public static class Media
{
    public static volatile string Title = "", Artist = "";
    public static volatile bool Has, Playing;

    const string A = ", Windows.Media.Control, ContentType=WindowsRuntime";
    const string NS = "Windows.Media.Control.GlobalSystemMediaTransportControls";
    static Type? mgrT, sessT, propsT, infoT;
    static MethodInfo? asTask;
    static object? mgr;
    static bool broken;
    static int busy;

    /// <summary>Refreshes in the background (called by the panel while it is open).</summary>
    public static void Refresh()
    {
        if (broken || Interlocked.Exchange(ref busy, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { Read(); }
            catch (Exception e) { Log.Write("media: unavailable (" + (e.InnerException ?? e).Message + ")"); broken = true; Has = false; }
            finally { Volatile.Write(ref busy, 0); }
        });
    }

    static object? Await(object? operation, Type result)
    {
        var task = (Task)asTask!.MakeGenericMethod(result).Invoke(null, new[] { operation })!;
        if (!task.Wait(5000)) throw new TimeoutException();
        return task.GetType().GetProperty("Result")!.GetValue(task);
    }

    static void Read()
    {
        if (mgrT == null)
        {
            var m = Type.GetType(NS + "SessionManager" + A, true)!;
            sessT = Type.GetType(NS + "Session" + A, true)!;
            propsT = Type.GetType(NS + "SessionMediaProperties" + A, true)!;
            infoT = Type.GetType(NS + "SessionPlaybackInfo" + A, true)!;
            var ext = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true)!;
            asTask = ext.GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethodDefinition && x.GetParameters().Length == 1
                && x.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            mgr = Await(m.GetMethod("RequestAsync")!.Invoke(null, null), m);
            mgrT = m;
        }
        object? session = mgr == null ? null : mgrT.GetMethod("GetCurrentSession")!.Invoke(mgr, null);
        if (session == null) { Has = false; Playing = false; Title = ""; Artist = ""; return; }
        object? props = Await(sessT!.GetMethod("TryGetMediaPropertiesAsync")!.Invoke(session, null), propsT!);
        string title = props == null ? "" : propsT!.GetProperty("Title")!.GetValue(props) as string ?? "";
        string artist = props == null ? "" : propsT!.GetProperty("Artist")!.GetValue(props) as string ?? "";
        object? info = sessT.GetMethod("GetPlaybackInfo")!.Invoke(session, null);
        int status = info == null ? 0 : Convert.ToInt32(infoT!.GetProperty("PlaybackStatus")!.GetValue(info));
        Title = title.Trim(); Artist = artist.Trim();
        Playing = status == 4; // Playing
        Has = Title.Length > 0 || Playing;
    }

    /// <summary>
    /// "play", "next" or "prev": asks the playing app directly (the same path as the CleanWinVista dock);
    /// if Windows doesn't accept it, sends the keyboard media key.
    /// </summary>
    public static void Command(string what)
    {
        string method = what == "next" ? "TrySkipNextAsync" : what == "prev" ? "TrySkipPreviousAsync" : "TryTogglePlayPauseAsync";
        byte key = what == "next" ? (byte)0xB0 : what == "prev" ? (byte)0xB1 : (byte)0xB3;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            bool done = false;
            try
            {
                if (!broken && mgrT != null && mgr != null)
                {
                    object? session = mgrT.GetMethod("GetCurrentSession")!.Invoke(mgr, null);
                    if (session != null) done = Await(sessT!.GetMethod(method)!.Invoke(session, null), typeof(bool)) is true;
                }
            }
            catch (Exception e) { Log.Write("media: " + (e.InnerException ?? e).Message); }
            if (!done) Key(key);
            Refresh();
        });
    }

    /// <summary>Media key: 0xB1 previous · 0xB3 play/pause · 0xB0 next.</summary>
    static void Key(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 2, UIntPtr.Zero);
    }
}
