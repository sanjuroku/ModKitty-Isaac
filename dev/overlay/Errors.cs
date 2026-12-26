// Writes the errors of a mod into ModKitty's log. Also compiled into the mods that do not use the shared window.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

static class Errors
{
    public const int Failed = 1;
    const int Most = 20;   // different errors in the log for each start
    static readonly HashSet<string> told = new HashSet<string>();
    static bool ending;

    // A mod that runs from another folder has no log. ModKitty and other mods write to the same file, so it may be busy for a moment.
    public static void Log(string text)
    {
        string here = AppDomain.CurrentDomain.BaseDirectory, file = Path.GetFullPath(Path.Combine(here, @"..\..\data\log.txt"));
        if (!File.Exists(file)) return;
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Path.GetFileName(here.TrimEnd('\\')) + ": " + text + "\r\n";
        for (int i = 0; i < 10; i++)
        {
            try { File.AppendAllText(file, line); return; }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            Thread.Sleep(20);
        }
    }

    // What the game or Windows can cause: a file is missing, in use or of another version. Anything else is a mistake in the mod.
    public static bool IsExpected(Exception e) { return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is Win32Exception; }

    // Each error once, a mistake with the place where it happened.
    public static void Report(string what, Exception e)
    {
        string text = what + ": " + (IsExpected(e) ? e.GetType().Name + ": " + e.Message : e.ToString());
        lock (told) if (told.Count >= Most || !told.Add(text)) return;
        Log(text);
    }

    // Runs the whole mod. An error nobody expected is logged and ends it with "Failed", instead of a window of Windows over the game.
    public static int Guarded(Func<int> body)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e) { End(e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { Report("ended by an error", (Exception)e.ExceptionObject); Environment.Exit(Failed); };
        try { int code = body(); return ending ? Failed : code; }
        catch (Exception e) { Report("ended by an error", e); return Failed; }
    }

    // Closes the windows, so that a mod can still put back what it changed.
    static void End(Exception error)
    {
        Report("ended by an error", error);
        if (ending) Environment.Exit(Failed);
        ending = true;
        try { Application.Exit(); } catch (Exception e) { Report("closing failed", e); Environment.Exit(Failed); }
    }
}
