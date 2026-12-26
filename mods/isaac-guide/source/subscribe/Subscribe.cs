// Subscribes to one workshop item for the Steam user who is signed in. Started only after the player has agreed to it.
// It uses the steam_api.dll of the game, which is a 32-bit file, so this is a program of its own.
// Subscribe.exe <game folder> <app> <item> [look]   "look" only tells the state and changes nothing.
// Prints "installed", "subscribed" (not downloaded yet) or a line that starts with "failed".
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class Subscribe
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string file);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr dll, string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init([Out] byte[] error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Plain();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Get();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint State(IntPtr ugc, ulong item);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ulong Add(IntPtr ugc, ulong item);

    static IntPtr dll;
    static T Find<T>(string name) where T : class
    {
        IntPtr p = GetProcAddress(dll, name); return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
    }
    static T Need<T>(string name) where T : class { T f = Find<T>(name); if (f == null) throw new InvalidOperationException("no " + name); return f; }

    static int Main(string[] a)
    {
        try { Console.WriteLine(Run(a[0], a[1], ulong.Parse(a[2]), a.Length > 3 && a[3] == "look")); return 0; }
        catch (Exception e) { Console.WriteLine("failed: " + e.Message.Replace("\r", "").Replace("\n", " ")); return 1; }
    }

    static string Run(string game, string app, ulong item, bool look)
    {
        Environment.SetEnvironmentVariable("SteamAppId", app); Environment.SetEnvironmentVariable("SteamGameId", app);
        dll = LoadLibraryW(Path.Combine(game, "steam_api.dll")); if (dll == IntPtr.Zero) throw new InvalidOperationException("steam_api.dll: error " + Marshal.GetLastWin32Error());
        byte[] error = new byte[1024]; int result = Need<Init>("SteamAPI_InitFlat")(error);
        if (result != 0) throw new InvalidOperationException("Steam: " + result + " " + Encoding.UTF8.GetString(error).Split('\0')[0]);
        try
        {
            Get ugc = null; for (int v = 15; v < 40 && ugc == null; v++) ugc = Find<Get>("SteamAPI_SteamUGC_v0" + v); if (ugc == null) throw new InvalidOperationException("no workshop");
            IntPtr u = ugc(); State state = Need<State>("SteamAPI_ISteamUGC_GetItemState"); Plain step = Need<Plain>("SteamAPI_RunCallbacks");
            if (u == IntPtr.Zero) throw new InvalidOperationException("no workshop"); 
            uint s = state(u, item); if (look) return "state " + s;
            // 1 subscribed, 4 installed, 8 needs an update
            if ((s & 1) == 0) Need<Add>("SteamAPI_ISteamUGC_SubscribeItem")(u, item);
            for (Stopwatch t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < 60; Thread.Sleep(200))
            {
                step();
                s = state(u, item);
                if ((s & 5) == 5 && (s & 8) == 0) return "installed";
                if ((s & 1) == 0 && t.Elapsed.TotalSeconds > 20) throw new InvalidOperationException("Steam did not subscribe");
            }
            return "subscribed";
        }
        finally { Need<Plain>("SteamAPI_Shutdown")(); }
    }
}
