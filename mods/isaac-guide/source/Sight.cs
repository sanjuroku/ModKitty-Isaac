// Finds items in a picture of the game by their icons. It only looks at pixels, never at the game itself.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

class Seen { public string Key; public double Match; public int X, Y; }

class Sight
{
    const int Side = 32, Pairs = 10;
    class Icon { public string Key; public int[] X, Y, V, Bright, Dark, Need; public double Size; public double[] Mean; public int[] In, Out; public int MidX, MidY; }
    readonly List<Icon> icons = new List<Icon>(), shots = new List<Icon>();   // shots: tears, bullets, backs of cards and common runes, only to tell them from items
    public int Count { get { return icons.Count; } }

    // "mods" is the folder of the game's mods, some of which draw items in another way; "" while they are turned off.
    public Sight(Dictionary<string, byte[]> all, string mods)
    {
        foreach (KeyValuePair<string, byte[]> k in all)
        {
            if (k.Key[0] == '!') continue; Add(k.Key, k.Value); if (k.Key[0] != '-' || k.Key.StartsWith("-card") || k.Key.StartsWith("-rune")) continue;
            // Items can take the colour out of tears.
            byte[] grey = (byte[])k.Value.Clone();
            for (int i = 0; i < grey.Length; i += 4) grey[i] = grey[i + 1] = grey[i + 2] = (byte)((grey[i] + grey[i + 1] * 2 + grey[i + 2]) / 4);
            Add(k.Key, grey);
        }
        if (mods != "") foreach (string mod in Directory.GetDirectories(mods)) if (!File.Exists(Path.Combine(mod, "disable.it"))) AddMod(mod);
    }

    void AddMod(string mod)
    {
        foreach (string part in Directory.GetDirectories(mod, "resources*")) foreach (string kind in new[] { "collectibles", "trinkets" })
        {
            string folder = Path.Combine(part, @"gfx\items", kind); if (!Directory.Exists(folder)) continue;
            foreach (string f in Directory.GetFiles(folder, "*.png"))
            {
                Match m = Regex.Match(Path.GetFileName(f), @"^(?:collectibles|trinket)_(\d+)_", RegexOptions.IgnoreCase);
                string key = kind.Substring(0, 1) + (m.Success ? int.Parse(m.Groups[1].Value) : 0);
                if (icons.Exists(delegate(Icon a) { return a.Key == key; })) using (Bitmap b = new Bitmap(f)) AddPart(key, b, 0, 0);
            }
        }
        // The mod "Animated Items" puts a moving picture in the place of many items. The numbers behind the names stand in a script of the game.
        string main = Path.Combine(mod, "main.lua"), names = Path.Combine(mod, @"..\..\resources\scripts\enums.lua"), text = File.Exists(main) ? File.ReadAllText(main) : "";
        if (!text.Contains("AnimatedPedestal") || !File.Exists(names)) return;
        Dictionary<string, string> ids = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(File.ReadAllText(names), @"(COLLECTIBLE_\w+)\s*=\s*(\d+)"))
            ids[m.Groups[1].Value] = "c" + m.Groups[2].Value;
        foreach (Match m in Regex.Matches(text, @"(?m)^animationfiles\[CollectibleType\.(\w+)\]\s*=\s*""([^""]+)"""))
        {
            string key, file = Path.Combine(mod, @"resources\gfx", m.Groups[2].Value); if (!ids.TryGetValue(m.Groups[1].Value, out key) || !File.Exists(file)) continue;
            string how = File.ReadAllText(file); Match sheet = Regex.Match(how, @"<Spritesheet Path=""([^""]+)"""); if (!sheet.Success) continue;
            string picture = Path.Combine(mod, @"resources\gfx", sheet.Groups[1].Value); if (!File.Exists(picture)) continue;
            // The pictures that stay the longest are enough; the others are close to them.
            Dictionary<string, int> time = new Dictionary<string, int>();
            foreach (Match f in Regex.Matches(how, @"XCrop=""(\d+)"" YCrop=""(\d+)"" Width=""32"" Height=""32""[^>]*? Delay=""(\d+)"""))
            {
                string at = f.Groups[1].Value + " " + f.Groups[2].Value;
                int t;
                time.TryGetValue(at, out t);
                time[at] = t + int.Parse(f.Groups[3].Value);
            }
            List<string> all = new List<string>(time.Keys); all.Sort(delegate(string p, string q) { return time[q].CompareTo(time[p]); });
            using (Bitmap b = new Bitmap(picture)) for (int i = 0; i < all.Count && i < Frames; i++) { string[] at = all[i].Split(' '); AddPart(key, b, int.Parse(at[0]), int.Parse(at[1])); }
        }
    }
    const int Frames = 6;
    void AddPart(string key, Bitmap from, int x, int y)
    {
        if (x + Side > from.Width || y + Side > from.Height) return;
        Add(key, Icons.Read(from, x, y));
    }

    void Add(string key, byte[] b)
    {
        List<int> x = new List<int>(), y = new List<int>(), v = new List<int>(); List<KeyValuePair<int, int>> light = new List<KeyValuePair<int, int>>();
        for (int i = 0; i < Side * Side; i++) if (b[i * 4 + 3] > 200)
        {
            light.Add(new KeyValuePair<int, int>(b[i * 4] + b[i * 4 + 1] * 2 + b[i * 4 + 2], x.Count)); x.Add(i % Side); y.Add(i / Side); for (int c = 0; c < 3; c++) v.Add(b[i * 4 + c]);
        }
        if (x.Count < 40) return;
        Icon a = new Icon(); a.Key = key; a.X = x.ToArray(); a.Y = y.ToArray(); a.V = v.ToArray();
        a.Mean = new double[3]; for (int i = 0; i < a.V.Length; i++) a.Mean[i % 3] += a.V[i] * 3.0 / a.V.Length;
        for (int i = 0; i < a.V.Length; i++) a.Size += Math.Pow(a.V[i] - a.Mean[i % 3], 2); a.Size = Math.Sqrt(a.Size);
        int left = Side, right = 0, top = Side, bottom = 0;
        for (int i = 0; i < a.X.Length; i++)
        {
            left = Math.Min(left, a.X[i]);
            right = Math.Max(right, a.X[i]);
            top = Math.Min(top, a.Y[i]);
            bottom = Math.Max(bottom, a.Y[i]);
        }
        a.MidX = (left + right) / 2; a.MidY = (top + bottom) / 2;
        if (key[0] == '-') { shots.Add(a); return; }
        Outline(a, b);
        // Pairs of a bright and a dark point: most places fail one of the first pairs.
        light.Sort(delegate(KeyValuePair<int, int> p, KeyValuePair<int, int> q) { return p.Key.CompareTo(q.Key); });
        a.Bright = new int[Pairs]; a.Dark = new int[Pairs]; a.Need = new int[Pairs]; int part = Math.Max(Pairs, light.Count / 4), shine = 0;
        // A dark icon has only a few bright points.
        while (shine < part && light[light.Count - 1 - shine].Key - light[0].Key > (light[light.Count - 1].Key - light[0].Key) * 0.4) shine++;
        for (int i = 0; i < Pairs; i++)
        {
            KeyValuePair<int, int> d = light[i * part / Pairs], l = light[light.Count - 1 - i * shine / Pairs]; a.Dark[i] = d.Value; a.Bright[i] = l.Value; a.Need[i] = (l.Key - d.Key) / 6;
        }
        if (a.Size * a.Size > a.X.Length * 600) icons.Add(a);   // one plain colour cannot be told from a floor
    }

    // Some icons are black but for a few points, and any white crumb on a dark floor would do. For them the floor must also be
    // brighter than the black line around the icon: here are the points of that line and their neighbours outside.
    static void Outline(Icon a, byte[] b)
    {
        double[] d = new double[a.X.Length]; for (int i = 0; i < a.V.Length; i++) d[i / 3] += Math.Pow(a.V[i] - a.Mean[i % 3], 2);
        Array.Sort(d); double most = 0; for (int i = 1; i <= 8; i++) most += d[d.Length - i]; if (most < a.Size * a.Size * 0.5) return;
        List<int> line = new List<int>(), floor = new List<int>();
        for (int i = 0; i < a.X.Length; i++) if (a.V[i * 3] + a.V[i * 3 + 1] * 2 + a.V[i * 3 + 2] < 160) for (int k = 0; k < 4; k++)
        {
            int x = a.X[i] + (k == 0 ? 1 : k == 1 ? -1 : 0), y = a.Y[i] + (k == 2 ? 1 : k == 3 ? -1 : 0);
            if (x >= 0 && y >= 0 && x < Side && y < Side && b[(y * Side + x) * 4 + 3] == 0) { line.Add(a.Y[i] * (Side + 2) + a.X[i]); floor.Add(y * (Side + 2) + x); }
        }
        a.In = line.ToArray(); a.Out = floor.ToArray();
    }
    static bool Outlined(Icon a, byte[] b)
    {
        int n = 0; for (int i = 0; i < a.In.Length; i++) { int p = a.In[i] * 3, q = a.Out[i] * 3; if (b[q] + b[q + 1] * 2 + b[q + 2] - b[p] - b[p + 1] * 2 - b[p + 2] > 16) n++; }
        return n * 100 >= a.In.Length * 70;
    }

    // Whether two looks show the same room from the same place: most edges of the first picture are still there.
    public int[] Light; public int Width;
    public static bool Still(int[] a, int[] b, int width)
    {
        if (a == null || b == null || a.Length != b.Length) return false; int edges = 0, same = 0;
        for (int p = 0; p + width * 2 < a.Length; p += 3) if (Math.Abs(a[p] - a[p + 2]) > 60 || Math.Abs(a[p] - a[p + width * 2]) > 60) { edges++; if (Math.Abs(a[p] - b[p]) < 40) same++; }
        return edges > 200 && same * 100 > edges * 65;
    }

    // The picture made smaller, so that one point is one point of the game's own drawings.
    class Picture
    {
        public int W, H, Stride; public byte[] All;
        public Picture(Bitmap from)
        {
            W = from.Width; H = from.Height; BitmapData d = from.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            Stride = d.Stride; All = new byte[Stride * H]; Marshal.Copy(d.Scan0, All, 0, All.Length); from.UnlockBits(d);
        }
        public void Shrink(byte[] to, int tw, int th, double scale, double down, double dx, double dy, bool parallel)
        {
            Action<int> row = delegate(int y)
            {
                int y0 = Math.Max(0, (int)Math.Round(y * down + dy)), y1 = Math.Min(H, Math.Max(y0 + 1, (int)Math.Round((y + 1) * down + dy)));
                for (int x = 0; x < tw; x++)
                {
                    int x0 = Math.Max(0, (int)Math.Round(x * scale + dx)), x1 = Math.Min(W, Math.Max(x0 + 1, (int)Math.Round((x + 1) * scale + dx))), n = 0, r = 0, g = 0, l = 0;
                    for (int j = y0; j < y1; j++) for (int i = x0, p = j * Stride + x0 * 4; i < x1; i++, p += 4) { l += All[p]; g += All[p + 1]; r += All[p + 2]; n++; }
                    int q = (y * tw + x) * 3; if (n == 0) { to[q] = to[q + 1] = to[q + 2] = 0; continue; } to[q] = (byte)(l / n); to[q + 1] = (byte)(g / n); to[q + 2] = (byte)(r / n);
                }
            };
            if (parallel) Parallel.For(0, th, row); else for (int y = 0; y < th; y++) row(y);
        }
    }

    // The paper of the pause menu covers the lower middle. A pin and other drawings on it look like items.
    static bool Paused(byte[] b, int w, int h)
    {
        int paper = 0, all = 0;
        for (int y = h * 70 / 100; y < h * 95 / 100; y++)
            for (int x = w * 42 / 100, p = (y * w + x) * 3; x < w * 68 / 100; x++, p += 3)
            {
                all++;
                if (Math.Abs(b[p] - 156) < 12 && Math.Abs(b[p + 1] - 180) < 12 && Math.Abs(b[p + 2] - 199) < 12) paper++;
            }
        return paper * 100 > all * 28;
    }

    // Nothing at all is returned while the game is paused.
    // "area" is in parts of the picture; "least" is how much an icon must look like the picture, 1 is the same.
    public List<Seen> Find(Bitmap from, double scale, RectangleF part, double least, int threads)
    {
        Picture pic = new Picture(from);
        int w = (int)(pic.W / scale), h = (int)(pic.H / scale);
        byte[] b = new byte[w * h * 3];
        pic.Shrink(b, w, h, scale, scale, 0, 0, true);
        if (Paused(b, w, h)) return null;
        int[] light = new int[w * h]; for (int i = 0; i < light.Length; i++) light[i] = b[i * 3] + b[i * 3 + 1] * 2 + b[i * 3 + 2];
        Light = light; Width = w;
        Rectangle area = new Rectangle((int)(part.X * w), (int)(part.Y * h), (int)(part.Width * w), (int)(part.Height * h));
        area.Intersect(new Rectangle(0, 0, w - Side, h - Side));
        List<Seen> all = new List<Seen>();
        ParallelOptions o = new ParallelOptions(); o.MaxDegreeOfParallelism = threads;
        Parallel.ForEach(icons, o, delegate(Icon a)
        {
            int[] bright = new int[Pairs], dark = new int[Pairs], at = Places(a, w); List<Seen> mine = new List<Seen>();
            for (int i = 0; i < Pairs; i++) { bright[i] = at[a.Bright[i]]; dark[i] = at[a.Dark[i]]; }
            for (int y = area.Top; y < area.Bottom; y++) for (int x = area.Left, p = y * w + x; x < area.Right; x++, p++)
            {
                int k = 0, miss = 0; for (; k < Pairs; k++) if (light[p + bright[k]] - light[p + dark[k]] < a.Need[k] && ++miss > 2) break;
                if (k < Pairs) continue;
                double m = Alike(a, at, b, p); if (m < Rough) continue;
                Seen s = mine.Count == 0 ? null : mine.Find(delegate(Seen t) { return Near(t, x, y, 3); });
                if (s == null) { s = new Seen(); s.Key = a.Key; mine.Add(s); } else if (s.Match >= m) continue; s.Match = m; s.X = x; s.Y = y;
            }
            if (mine.Count == 0) return;
            // Icons seldom stand exactly on the points of the smaller picture.
            const int W = Side + 2; byte[] near = new byte[W * W * 3]; int[] there = Places(a, W);
            // An item on a pedestal grows and shrinks all the time, from the middle of its lower edge.
            if (a.In != null) foreach (Seen s in mine) s.Match = 0;
            foreach (Seen s in mine) for (int k = 0; k < Wide.Length; k++) for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
            {
                double step = k == 0 ? 4 : 2, sx = scale * Wide[k], sy = scale * High[k];
                pic.Shrink(near, W, W, sx, sy, (s.X + dx / step - (Wide[k] - 1) * Side / 2) * scale, (s.Y + dy / step - (High[k] - 1) * Side / 2) * scale, false);
                double m = Alike(a, there, near, 0); if (m > s.Match && (a.In == null || Outlined(a, near))) s.Match = m;
            }
            foreach (Seen s in mine) if (s.Match >= (a.X.Length < 150 ? least + 0.03 : least) && !Shot(pic, scale, a, s)) lock (all) all.Add(s);   // little pictures are easily found by chance
        });
        // The best one of each place.
        all.Sort(delegate(Seen p, Seen q) { return q.Match.CompareTo(p.Match); }); List<Seen> r = new List<Seen>();
        foreach (Seen s in all) if (!r.Exists(delegate(Seen t) { return Near(t, s.X, s.Y, 20); })) r.Add(s);
        return r;
    }
    // Whether a tear, a bullet, the back of a card or a common rune looks more like what was found at this place than the item does. They come in many sizes.
    bool Shot(Picture pic, double scale, Icon a, Seen s)
    {
        if (shots.Count == 0 || a.X.Length > 500) return false;
        const int W = Side + 2; byte[] near = new byte[W * W * 3];
        foreach (Icon t in shots)
        {
            if (t.X.Length * 2 < a.X.Length || t.X.Length > a.X.Length * 2) continue; int[] at = Places(t, W);
            pic.Shrink(near, W, W, scale, scale, (s.X + a.MidX - t.MidX) * scale, (s.Y + a.MidY - t.MidY) * scale, false); if (Alike(t, at, near, 0) < 0.75) continue;
            // Half points first, then quarters around the best place.
            double most = 0, mx = 0, my = 0, ms = 1;
            foreach (double size in Sizes)
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        double m = ShotAt(pic, scale, a, s, t, at, near, size, dx / 2.0, dy / 2.0);
                        if (m > most) { most = m; mx = dx / 2.0; my = dy / 2.0; ms = size; }
                    }
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) most = Math.Max(most, ShotAt(pic, scale, a, s, t, at, near, ms, mx + dx / 4.0, my + dy / 4.0));
            if (most >= s.Match) return true;
        }
        return false;
    }
    static double ShotAt(Picture pic, double scale, Icon a, Seen s, Icon t, int[] at, byte[] near, double size, double dx, double dy)
    {
        pic.Shrink(near, Side + 2, Side + 2, scale * size, scale * size, (s.X + a.MidX + dx - t.MidX * size) * scale, (s.Y + a.MidY + dy - t.MidY * size) * scale, false); return Alike(t, at, near, 0);
    }
    static readonly double[] Sizes = { 1, 0.9, 1.1 };
    const double Rough = 0.6;
    static readonly double[] Wide = { 1, 1, 1.08 }, High = { 1, 1.04, 0.98 };
    static bool Near(Seen s, int x, int y, int most) { return Math.Abs(s.X - x) < most && Math.Abs(s.Y - y) < most; }
    static int[] Places(Icon a, int w) { int[] at = new int[a.X.Length]; for (int i = 0; i < at.Length; i++) at[i] = a.Y[i] * w + a.X[i]; return at; }

    // Each colour is compared around its own mean; otherwise a plain floor looks like a plain icon.
    static double Alike(Icon a, int[] at, byte[] b, int p)
    {
        int s0 = 0, s1 = 0, s2 = 0, n = at.Length; long square = 0, both = 0; int[] v = a.V;
        for (int i = 0, j = 0; i < n; i++, j += 3)
        {
            int q = (p + at[i]) * 3, x = b[q], y = b[q + 1], z = b[q + 2];
            s0 += x;
            s1 += y;
            s2 += z;
            square += x * x + y * y + z * z;
            both += x * v[j] + y * v[j + 1] + z * v[j + 2];
        }
        double size = square - ((double)s0 * s0 + (double)s1 * s1 + (double)s2 * s2) / n;
        return size < n * 60 ? 0 : (both - s0 * a.Mean[0] - s1 * a.Mean[1] - s2 * a.Mean[2]) / (Math.Sqrt(size) * a.Size);
    }
}
