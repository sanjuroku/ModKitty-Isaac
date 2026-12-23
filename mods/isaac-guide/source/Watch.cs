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
    class Place { public int X, Y; public int[] Light; public DateTime Time, Moved; }
    readonly Dictionary<string, Place> places = new Dictionary<string, Place>();
    public List<Seen> Items = new List<Seen>();
    public bool Ready { get { return !failed && (icons.Ready || icons.Busy); } }

    // "picture" takes the place of the screen in a test.
    public Watch(Process game, Icons icons, string picture, string mods) { this.game = game; this.icons = icons; this.picture = picture; this.mods = mods; }

    // The game draws in whole steps in a large window. Measured in pictures from 720 to 2160 points high.
    static double Scale(int height) { double s = Math.Floor(height / 249.0 + 0.02); return s < 3 ? height / 270.0 : s; }

    List<Seen> See(IntPtr window)
    {
        if (sight == null) sight = new Sight(icons.All(), modsOff ? "" : mods);
        using (Bitmap b = window == IntPtr.Zero ? new Bitmap(picture) : Take(window))
            // Without the hearts, the map and the things in hand along the border.
            return b == null ? null : sight.Find(b, Scale(b.Height), new RectangleF(0.1f, 0.12f, 0.8f, 0.76f), 0.92, 2);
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
            Place p; bool one = l.FindAll(delegate(Seen y) { return y.Key == x.Key; }).Count == 1; if (!one) { r.Add(x); continue; }
            if (!places.TryGetValue(x.Key, out p)) places[x.Key] = p = new Place();
            else if ((Math.Abs(p.X - x.X) > 6 || Math.Abs(p.Y - x.Y) > 6) && now - p.Time < TimeSpan.FromSeconds(30) && Sight.Still(p.Light, light, width)) p.Moved = now;
            p.X = x.X; p.Y = x.Y; p.Light = light; p.Time = now; if (now - p.Moved > TimeSpan.FromMinutes(3)) r.Add(x);
        }
        return r;
    }

    bool Set(List<Seen> l)
    {
        empty = 0; l.Sort(delegate(Seen a, Seen b) { return a.X - b.X; });
        string s = ""; foreach (Seen x in l) s += x.Key + " "; Items = l; if (s == shown) return false; shown = s; return true;
    }
}
