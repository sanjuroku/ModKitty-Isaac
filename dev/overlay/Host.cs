// Starts a guide mod: options, one copy at a time, ending with the game, pictures for tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Host
{
    const int Unsupported = 2, AlreadyRunning = 3;
    public const string FallbackFont = "Microsoft YaHei UI";
    readonly string[] args;
    public string GameFolder;
    public Process Game;   // null for a picture
    public readonly string Here = AppDomain.CurrentDomain.BaseDirectory;

    Host(string[] args) { this.args = args; }

    public string Option(string name, string other) { int at = Array.IndexOf(args, "--" + name); return at >= 0 && at + 1 < args.Length ? args[at + 1] : other; }
    public int Number(string name, int other) { int v; return int.TryParse(Option(name, ""), out v) ? v : other; }
    public static string Folder(Environment.SpecialFolder which, string rest) { return Path.Combine(Environment.GetFolderPath(which), rest); }
    public static string LocalLow(string rest) { return Folder(Environment.SpecialFolder.UserProfile, @"AppData\LocalLow\" + rest); }

    public static bool IsReadError(Exception e)
    {
        return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidCastException
            || e is KeyNotFoundException || e is FormatException || e is OverflowException || e is IndexOutOfRangeException || e is NullReferenceException
            || (e is InvalidOperationException && !(e is ObjectDisposedException));
    }

    // Reads a file that the game may have open.
    public static byte[] Read(string file)
    {
        using (FileStream s = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return new BinaryReader(s).ReadBytes((int)s.Length);
    }
    public static string ReadText(string file) { return Encoding.UTF8.GetString(Read(file)).TrimStart('\ufeff'); }
    public static Dictionary<string, object> Json(string text)
    {
        JavaScriptSerializer j = new JavaScriptSerializer(); j.MaxJsonLength = int.MaxValue; j.RecursionLimit = 500;
        return (Dictionary<string, object>)j.DeserializeObject(text);
    }

    // Adds a line to ModKitty's log. A mod that runs from another folder has none.
    public static void Log(string text)
    {
        string here = AppDomain.CurrentDomain.BaseDirectory, file = Path.GetFullPath(Path.Combine(here, @"..\..\data\log.txt"));
        try { if (File.Exists(file)) File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Path.GetFileName(here.TrimEnd('\\')) + ": " + text + "\r\n"); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // Written beside the old file first, so that there is always a complete one. Another program may be reading the file for a moment;
    // when it stays busy, what is in memory is written with the next change.
    public static void Write(string file, params string[] lines)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllLines(file + ".new", lines, Encoding.UTF8);
                if (File.Exists(file)) File.Replace(file + ".new", file, null); else File.Move(file + ".new", file);
                return;
            }
            catch (Exception e)
            {
                if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                if (i == 5) { Log(Path.GetFileName(file) + " could not be saved: " + e.Message); return; }
            }
            System.Threading.Thread.Sleep(20);
        }
    }

    // The style is kept beside the notes; without a file for these it is not saved.
    public static void LoadStyle(string[] args, string notes)
    {
        Host h = new Host(args);
        Style.Now = new Style(h.Option("style", notes == null ? null : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(notes)), "overlay-style.txt")), h.Option("font", Style.Fonts[0]));
        using (Font f = new Font(Style.Now.Font, 12)) if (f.Name != Style.Now.Font) Style.Now.Font = FallbackFont;
    }

    // "names": the processes of the game; "make" reads the game's data and may refuse with an InvalidDataException.
    // "fits": for process names that other games have too; waits a little for the game to load what is looked for.
    public static int Run(string[] args, string id, string[] names, Func<Host, Guide> make) { return Run(args, id, names, make, null); }
    public static int Run(string[] args, string id, string[] names, Func<Host, Guide> make, Predicate<Process> fits)
    {
        Host h = new Host(args);
        // Before the first font: the text size is fixed from then on.
        bool shot = Array.IndexOf(args, "--shot") >= 0;
        if (!shot)
            try { if (!Native.SetProcessDpiAwarenessContext((IntPtr)(-4))) Native.SetProcessDPIAware(); }
            catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
        string notes = h.Option("notes", shot ? null : Path.GetFullPath(Path.Combine(h.Here, @"..\..\mod-data\" + id + ".txt")));
        LoadStyle(args, notes);
        if (shot) return h.Shot(make);

        string only = h.Option("process", "");   // the stand-in of a test
        Stick.File = h.Option("stick", null);
        QuietForm.Unseen = only != "" && h.Number("unseen", 0) == 1;
        using (Mutex m = new Mutex(false, "ModKitty-" + id + only))
        {
            // After an option change the old one may need a moment to end.
            try { if (!m.WaitOne(3000)) return AlreadyRunning; } catch (AbandonedMutexException) { }
            Process game = null;
            if (only != "") names = new[] { only };
            DateTime end = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                foreach (string n in names) foreach (Process p in Process.GetProcessesByName(n)) if (game == null && (fits == null || fits(p))) game = p;
                if (game != null) break;
                if (fits == null) return 0;
                if (DateTime.UtcNow > end) return Unsupported;
                Thread.Sleep(300);
            }
            Guide guide;
            try
            {
                h.GameFolder = h.Option("game", "");
                if (h.GameFolder == "") h.GameFolder = Path.GetDirectoryName(game.MainModule.FileName);
                h.Game = game;
                guide = make(h);
            }
            catch (Exception e) { if (IsReadError(e) || e is System.ComponentModel.Win32Exception) { Console.Error.WriteLine(e.Message); return Unsupported; } throw; }
            guide.Notes = new Notes(notes);
            Process parent = null;
            try { if (h.Number("parent", 0) != 0) parent = Process.GetProcessById(h.Number("parent", 0)); } catch (ArgumentException) { return 0; }
            float scale; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Application.Run(new Overlay(game, parent, guide, scale));
            return 0;
        }
    }

    // As it looks in front of a picture of the game.
    static Bitmap Over(Overlay o, Bitmap window, string game)
    {
        Bitmap all = new Bitmap(window.Width, window.Height);
        using (Graphics g = Graphics.FromImage(all)) using (Bitmap back = new Bitmap(game)) using (Bitmap solid = o.SolidPicture()) using (ImageAttributes a = new ImageAttributes())
        {
            g.DrawImage(back, new Rectangle(0, 0, back.Width, back.Height)); a.SetColorMatrix(new ColorMatrix { Matrix33 = (float)o.Opacity });
            g.DrawImage(window, new Rectangle(Point.Empty, window.Size), 0, 0, window.Width, window.Height, GraphicsUnit.Pixel, a); if (Style.Now.Apart) g.DrawImage(solid, new Rectangle(Point.Empty, solid.Size));
        }
        return all;
    }

    // --shot picture.png --game folder [--tab n] [--search text] [--notes file] [--style file] [--all 1] [--hint 1] [--folded 1] [--over game.png] [--pid n]: a picture and a text file of one page; tab -1 is the style page.
    int Shot(Func<Host, Guide> make)
    {
        GameFolder = Option("game", "");
        if (Number("pid", 0) != 0) Game = Process.GetProcessById(Number("pid", 0));
        Guide guide = make(this);
        guide.Notes = new Notes(Option("notes", null)); guide.Notes.ReadOnly = true; guide.Notes.Folded = Number("folded", 0) == 1; guide.Notes.All = Number("all", 0) == 1;
        guide.Look();
        using (Overlay o = new Overlay(null, null, guide, Number("scale", 1)))
        {
            o.ShowAll(Number("tab", 0), Option("search", ""));
            string file = Option("shot", "");
            using (Bitmap b = new Bitmap(o.Width, o.Height)) { o.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); if (Number("hint", 0) == 1) { o.ShowFirstHint(); o.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); }
                if (Option("over", "") != "") Over(o, b, Option("over", "")).Save(file); else b.Save(file); }
            File.WriteAllText(file + ".txt", o.AsText(), Encoding.UTF8);
        }
        return 0;
    }
}
