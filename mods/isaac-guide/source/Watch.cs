// Looks at the game's window about every two seconds, while the game itself cannot tell what lies in the room.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

class Watch
{
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern bool GetClientRect(IntPtr h, int[] r);
    [DllImport("user32")] static extern bool ClientToScreen(IntPtr h, ref Point p);

    readonly Process game; readonly Icons icons; readonly string picture, mods; bool modsOff;
    Sight sight; Task<List<Seen>> work; DateTime next; string shown = ""; int empty; bool failed, again; List<Seen> before = new List<Seen>();
    class Place { public List<Seen> Spots = new List<Seen>(); public Seen Last; public int New; public int[] Light; public DateTime Time, Moved; }
    readonly Dictionary<string, Place> places = new Dictionary<string, Place>();
    public List<Seen> Items = new List<Seen>();
    public bool Ready { get { return !failed && (icons.Ready || icons.Busy); } }

    // "picture" takes the place of the screen in a test.
    public Watch(Process game, Icons icons, string picture, string mods) { this.game = game; this.icons = icons; this.picture = picture; this.mods = mods; }

    // The game draws in whole steps in a large window. Measured in pictures from 720 to 2160 points high.
    // A small window can have a whole step or one between: 583 points high was drawn at 2, not at 2.16.
    static double[] Scales(int height)
    {
        double whole = Math.Floor(height / 249.0 + 0.02);
        double between = height / 270.0;
        if (whole >= 3 || Math.Abs(whole - between) < 0.01) return new[] { whole };
        return new[] { between, whole };
    }

    // A new size of the window or other items, not every look.
    static string told = "";
    static int looks;
    static void Tell(Bitmap picture, List<Seen> found)
    {
        List<string> keys = found.ConvertAll(delegate(Seen x) { return x.Key; });
        keys.Sort();
        string now = picture.Width + " x " + picture.Height + " " + string.Join(" ", keys.ToArray());
        if (now == told || ++looks > 40) return;   // leaves room in the log for the rest
        told = now;
        string text = "screen " + picture.Width + " x " + picture.Height + ", scales";
        foreach (double scale in Scales(picture.Height)) text += " " + scale.ToString("0.00");
        text += "; sees";
        foreach (Seen x in found) text += " " + x.Key + " (" + x.Match.ToString("0.000") + ")";
        Trace.Write(text + (found.Count == 0 ? " nothing" : ""));
    }

    // Everything found at the scale whose best icon fits best; the other scale is wrong for the whole picture.
    static List<Seen> Best(Sight sight, Bitmap picture)
    {
        // Without the hearts, the map and the things in hand along the border.
        RectangleF area = new RectangleF(0.1f, 0.12f, 0.8f, 0.76f);
        List<Seen> best = null;
        double most = -1;
        int[] light = null;
        int width = 0;
        foreach (double scale in Scales(picture.Height))
        {
            List<Seen> found = sight.Find(picture, scale, area, 0.92, 2);
            if (found == null) return null;   // paused
            double match = found.Count == 0 ? 0 : found[0].Match;   // the best one comes first
            if (match <= most) continue;
            best = found;
            most = match;
            light = sight.Light;
            width = sight.Width;
        }
        sight.Light = light;
        sight.Width = width;
        Tell(picture, best);
        return best;
    }

    List<Seen> See(IntPtr window)
    {
        if (sight == null) sight = new Sight(icons.All(), modsOff ? "" : mods);
        using (Bitmap b = window == IntPtr.Zero ? new Bitmap(picture) : Take(window))
            return b == null ? null : Best(sight, b);
    }
    static Bitmap Take(IntPtr window)
    {
        int[] r = new int[4]; Point p = Point.Empty; if (!GetClientRect(window, r) || r[2] < 640 || r[3] < 360 || !ClientToScreen(window, ref p)) return null;
        Bitmap b = new Bitmap(r[2], r[3], PixelFormat.Format32bppRgb);
        try { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(p, Point.Empty, b.Size); return b; }
        catch (Win32Exception) { b.Dispose(); return null; }   // locked screen
    }

    public bool Look(bool on, bool off)
    {
        if (work != null)
        {
            if (!work.IsCompleted) { if (picture == "") return false; try { work.Wait(); } catch (AggregateException) { } }
            Task<List<Seen>> done = work; work = null;
            if (done.IsFaulted) { failed = true; Host.Log("reading the picture failed: " + done.Exception.GetBaseException().Message); Set(new List<Seen>()); return true; }
            List<Seen> l = done.Result; next = DateTime.UtcNow.AddSeconds(2); if (l == null || !on) return false;
            if (picture == "") l = Resting(l, sight == null ? null : sight.Light, sight == null ? 0 : sight.Width, places, DateTime.UtcNow);
            if (picture == "" && !Settled(l)) { next = DateTime.UtcNow.AddMilliseconds(350); return false; }
            // Someone can stand in front of an item for a moment.
            if (l.Count == 0 && Items.Count > 0 && ++empty < 2) return false;
            return Set(l);
        }
        if (off != modsOff) { modsOff = off; sight = null; }
        if (icons.Busy) return false;
        if (!on || !Ready) return Set(new List<Seen>());
        IntPtr w = IntPtr.Zero;
        if (picture == "") { if (game == null || DateTime.UtcNow < next) return false; game.Refresh(); w = game.MainWindowHandle; if (w == IntPtr.Zero || GetForegroundWindow() != w) return false; }
        work = Task.Run(delegate { return See(w); });
        return picture != "" && Look(on, off);
    }

    // Something new is shown only if a second look, soon after the first, finds it at the same place: tears and other shots have moved on by then.
    // False: look again before anything is shown.
    bool Settled(List<Seen> l)
    {
        Predicate<Seen> known = delegate(Seen x) { return Items.Exists(delegate(Seen y) { return y.Key == x.Key; }); };
        if (!again && !l.TrueForAll(known)) { again = true; before = new List<Seen>(l); return false; }
        if (again) l.RemoveAll(delegate(Seen x) { return !known(x) && !before.Exists(delegate(Seen y) { return y.Key == x.Key && Math.Abs(y.X - x.X) <= 3 && Math.Abs(y.Y - x.Y) <= 3; }); });
        again = false; return true;
    }

    // What follows a player or flies around looks like its item but does not stay where it is, unlike an item in the same picture of the room.
    static List<Seen> Resting(List<Seen> l, int[] light, int width, Dictionary<string, Place> places, DateTime now)
    {
        List<Seen> r = new List<Seen>();
        foreach (Seen x in l)
        {
            Place p; if (!places.TryGetValue(x.Key, out p)) places[x.Key] = p = new Place();
            if (now - p.Time > TimeSpan.FromSeconds(30) || (p.Time != now && !Sight.Still(p.Light, light, width))) { p.Spots.Clear(); p.Last = null; p.New = 0; }
            // The game's own description shows the icon a second time, and the player often covers the item then. An item is found again
            // where it was before; what follows a player is at a new place each time.
            Seen spot = p.Spots.Find(delegate(Seen y) { return Math.Abs(y.X - x.X) <= 6 && Math.Abs(y.Y - x.Y) <= 6; }); bool one = l.FindAll(delegate(Seen y) { return y.Key == x.Key; }).Count == 1;
            if (spot != null) { if (spot != p.Last) { p.New = 0; p.Moved = DateTime.MinValue; } }
            else { if (p.Last != null && one && ++p.New >= 2) p.Moved = now; p.Spots.Add(spot = x); if (p.Spots.Count > 6) p.Spots.RemoveAt(0); }
            p.Last = spot; p.Light = light; p.Time = now; if (!one || now - p.Moved > TimeSpan.FromMinutes(3)) r.Add(x);
        }
        return r;
    }

    bool Set(List<Seen> l)
    {
        empty = 0; l.Sort(delegate(Seen a, Seen b) { return a.X - b.X; });
        // Each item once, however often its icon is on the screen: the text would be the same.
        HashSet<string> once = new HashSet<string>(); l = l.FindAll(delegate(Seen x) { return once.Add(x.Key); });
        string s = ""; foreach (Seen x in l) s += x.Key + " "; Items = l; if (s == shown) return false; shown = s; return true;
    }
}
