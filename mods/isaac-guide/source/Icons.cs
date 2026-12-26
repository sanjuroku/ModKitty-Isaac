// The game's own item icons, kept in mod-data. They are taken from the player's own game when they are missing or older than the game,
// so the file never has to be handed on together with this program.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

class Icons
{
    public const int Side = 32;
    readonly string file, game; string other;   // other: the mod "External Item Descriptions", which has small pictures of cards and pills
    readonly Dictionary<string, Image> images = new Dictionary<string, Image>();
    Dictionary<string, byte[]> all; DateTime read;

    public Icons(string file, string game, string other) { this.file = file; this.game = game; this.other = other; }

    string Pack(string name) { return Path.Combine(game, @"resources\packed", name); }
    string Tool { get { return Path.Combine(game, @"tools\ResourceExtractor\ResourceExtractor.exe"); } }
    bool Old { get { return !File.Exists(file) || (File.Exists(Pack("afterbirthp.a")) && File.GetLastWriteTimeUtc(file) < File.GetLastWriteTimeUtc(Pack("afterbirthp.a"))) || !HasCards(); } }
    // A file made before 1.8.0 has no cards, one made before 1.11.2 has no shots and backs of cards, one made before 1.12.0 no numbers.
    bool HasCards() { try { return All().ContainsKey("k81") && All().ContainsKey(Numbers); } catch (IOException) { return false; } catch (InvalidDataException) { return false; } }
    public bool CanMake { get { return File.Exists(Tool) && File.Exists(Pack("graphics.a")); } }
    public bool Ready { get { return File.Exists(file); } }

    Task making;
    public bool Busy { get { return making != null; } }
    public void Start() { if (Old && CanMake) making = Task.Run(delegate { Update(); }); }
    // True once, when they are done.
    public bool Look()
    {
        if (making == null || !making.IsCompleted) return false;
        if (making.IsFaulted) Host.Log("taking the icons from the game failed: " + making.Exception.GetBaseException().Message);
        making = null; numbers = null; images.Clear(); return true;
    }

    // Each icon is 32 x 32 pixels: blue, green, red, opacity.
    public Dictionary<string, byte[]> All() { lock (images) return Load(); }
    Dictionary<string, byte[]> Load()
    {
        if (all != null && read == File.GetLastWriteTimeUtc(file)) return all;
        Dictionary<string, byte[]> d = new Dictionary<string, byte[]>(); read = File.GetLastWriteTimeUtc(file);
        using (BinaryReader r = new BinaryReader(new GZipStream(new MemoryStream(File.ReadAllBytes(file)), CompressionMode.Decompress)))
            for (int n = r.ReadInt32(); n > 0; n--) { string key = r.ReadString(); d[key] = r.ReadBytes(Side * Side * 4); }
        return all = d;
    }

    // The quality and the charges of each item, from the game's own lists, kept beside the icons: two bytes for each number, the quality plus one.
    const string Numbers = "!numbers"; byte[] numbers;
    static readonly string[] Lists = { "resources/items_metadata.xml", "resources/items.xml" };
    public int Quality(int item) { return Number(item * 2) - 1; }
    public int Charge(int item) { return Number(item * 2 + 1); }
    int Number(int at)
    {
        if (numbers == null) { if (Busy || !Ready || !All().TryGetValue(Numbers, out numbers)) return 0; }
        return at >= 0 && at < numbers.Length ? numbers[at] : 0;
    }
    static void Count(string text, byte[] to)
    {
        foreach (Match m in Regex.Matches(text, @"<(item|active)\s[^>]*>"))
        {
            int id = Value(m.Value, "id"), n = Value(m.Value, m.Groups[1].Value == "item" ? "quality" : "maxcharges"); if (id <= 0 || id * 2 + 1 >= to.Length || n < 0) continue;
            // Only charges that are counted in rooms, like the small mod in the game does.
            if (m.Groups[1].Value == "item") to[id * 2] = (byte)(n + 1); else if (n < 100 && !Regex.IsMatch(m.Value, "chargetype=\"(?!normal)")) to[id * 2 + 1] = (byte)n;
        }
    }
    static int Value(string text, string name) { Match m = Regex.Match(text, @"\s" + name + @"=""(\d{1,6})"""); return m.Success ? int.Parse(m.Groups[1].Value) : -1; }

    // Cards, runes and soul stones by their number (k); pills by their colour (q), or just some pill (p).
    readonly Dictionary<string, List<Rectangle>> places = new Dictionary<string, List<Rectangle>>(); Bitmap sheet;
    Image Small(string key)
    {
        try
        {
            string start = Path.Combine(other ?? "", @"resources\gfx\eid_cardspills"); if (other == null || !File.Exists(start + ".anm2") || !File.Exists(start + ".png")) return null;
            if (sheet == null)
            {
                foreach (string part in Regex.Split(File.ReadAllText(start + ".anm2"), "<Animation Name=\""))
                {
                    List<Rectangle> l = places[part.Substring(0, Math.Max(0, part.IndexOf('"')))] = new List<Rectangle>();
                    foreach (Match m in Regex.Matches(part, @"XCrop=""(\d+)"" YCrop=""(\d+)"" Width=""(\d+)"" Height=""(\d+)"""))
                        l.Add(new Rectangle(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value),
                            int.Parse(m.Groups[4].Value)));
                }
                using (Bitmap p = new Bitmap(start + ".png")) sheet = new Bitmap(p);   // a copy: the file would stay locked
            }
            List<Rectangle> all;
            int n = key[0] == 'p' ? 0 : int.Parse(key.Substring(1)) - 1;
            if (!places.TryGetValue(key[0] == 'k' ? "Cards" : "Pills", out all) || n < 0 || n >= all.Count) return null;
            Rectangle r = all[n]; int side = Math.Max(24, Math.Max(r.Width, r.Height)); Bitmap b = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b)) g.DrawImage(sheet, new Rectangle((side - r.Width) / 2, (side - r.Height) / 2, r.Width, r.Height), r, GraphicsUnit.Pixel);
            return b;
        }
        catch (Exception e) { Host.Log("no pictures of cards and pills: " + e.Message); return null; }
    }

    // Items of other mods: the file of their picture, or "". Their numbers can change, so what was read is forgotten then.
    public Func<string, string> Pictures;
    public void Forget() { images.Clear(); }
    public void Use(string folder) { other = folder; sheet = null; places.Clear(); images.Clear(); }

    // Called by the window only.
    public Image Of(string key)
    {
        Image i; if (images.TryGetValue(key, out i)) return i;
        if ("kpq".IndexOf(key[0]) >= 0) { i = Small(key); if (i != null || key[0] != 'k') return images[key] = i; }
        if (Pictures != null)
        {
            string file = Pictures(key);
            if (file != "")
            {
                try
                {
                    using (Bitmap p = new Bitmap(file))
                        return images[key] = p.Clone(new Rectangle(0, 0, Math.Min(Side, p.Width), Math.Min(Side, p.Height)),
                            PixelFormat.Format32bppArgb);
                }
                catch (Exception e) { Host.Log("no picture of " + key + ": " + e.Message); return images[key] = null; }
            }
        }
        if (Busy || !Ready) return null;
        byte[] b; if (!All().TryGetValue(key, out b)) return images[key] = null;
        Bitmap m = new Bitmap(Side, Side, PixelFormat.Format32bppArgb); BitmapData d = m.LockBits(new Rectangle(0, 0, Side, Side), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(b, 0, d.Scan0, b.Length); m.UnlockBits(d); return images[key] = m;
    }

    public static byte[] Read(Bitmap from, int x, int y)
    {
        byte[] b = new byte[Side * Side * 4]; BitmapData d = from.LockBits(new Rectangle(x, y, Side, Side), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        for (int i = 0; i < Side; i++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + i * d.Stride), b, i * Side * 4, Side * 4);
        from.UnlockBits(d); return b;
    }

    // ---- Taking them out of the game ----

    public void Update()
    {
        if (!Old || !CanMake) return;
        SortedDictionary<string, byte[]> found = new SortedDictionary<string, byte[]>(StringComparer.Ordinal); List<string> names = new List<string>();
        foreach (string line in File.ReadAllLines(Path.Combine(Path.GetDirectoryName(Tool), "filelist.txt")))
            if (Key(line) != null || Sheet(line) != null || Shots(line) != null || Array.IndexOf(Lists, line.Trim()) >= 0) names.Add(line.Trim());
        WithTool(names, found);
        if (found.Count < 500) throw new InvalidDataException("only " + found.Count + " icons found in the game");
        using (MemoryStream m = new MemoryStream())
        {
            using (BinaryWriter w = new BinaryWriter(new GZipStream(m, CompressionMode.Compress)))
            {
                w.Write(found.Count);
                foreach (KeyValuePair<string, byte[]> k in found) { w.Write(k.Key); w.Write(k.Value); }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file + ".new", m.ToArray());
            lock (images) { if (File.Exists(file)) File.Delete(file); File.Move(file + ".new", file); }
        }
        Host.Log("took " + found.Count + " item icons from the game");
    }

    static string Key(string name)
    {
        Match m = Regex.Match(name, @"^resources/gfx/items/(collectibles/collectibles|trinkets/trinket)_(\d+)_[^/]*\.png\s*$",
            RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Substring(0, 1).ToLowerInvariant() + int.Parse(m.Groups[2].Value) : null;
    }
    // The cards that look like no other one on the ground: number of the card, column and row in the sheet. All tarot cards, for example, look the same.
    static readonly int[] Cards = { 43, 0, 3, 45, 1, 2, 47, 2, 0, 49, 0, 1, 50, 1, 1, 51, 1, 3, 78, 2, 2, 80, 3, 0 }, Runes = { 41, 2, 4, 55, 3, 4 };
    // The backs that many cards share, column and row: tarot, playing cards, Magic, reversed tarot, treasure. Get Out of Jail Free looks much like the first.
    // The two shapes of the common runes: the second one is a Black Rune in another colour.
    static readonly int[] Backs = { 0, 0, 1, 0, 0, 2, 2, 1, 2, 3 }, Common = { 0, 3, 1, 3 };
    static int[] Sheet(string name)
    {
        Match m = Regex.Match(name, @"^resources/gfx/items/pick ups/pickup_(017_card|007_pill|soulstones)\.png\s*$", RegexOptions.IgnoreCase); if (!m.Success) return null;
        if (m.Groups[1].Value[2] == '7') return m.Groups[1].Value[1] == '1' ? Cards : Runes;
        int[] souls = new int[17 * 3]; for (int i = 0; i < 17; i++) { souls[i * 3] = 81 + i; souls[i * 3 + 1] = i % 8; souls[i * 3 + 2] = i / 8; } return souls;
    }
    // Tears and the shots of enemies, 32 x 32 each. Some look like an item; these pictures tell them apart. Their keys start with "-".
    static string Shots(string name)
    {
        Match m = Regex.Match(name, @"^resources/gfx/(bulletatlas|hushbullets|puke_bullets|tears_multidimensional)\.png\s*$",
            RegexOptions.IgnoreCase);
        return m.Success ? "-" + m.Groups[1].Value.ToLowerInvariant() : null;
    }
    static void Add(string name, Stream picture, SortedDictionary<string, byte[]> to)
    {
        int[] sheet = Sheet(name); string shots = Shots(name);
        using (Bitmap b = new Bitmap(picture))
            if (shots != null)
            {
                for (int y = 0; y < 8 && (y + 1) * Side <= b.Height; y++)
                    for (int x = 0; x < 8 && (x + 1) * Side <= b.Width; x++) to[shots + " " + x + " " + y] = Read(b, x * Side, y * Side);
            }
        else if (sheet != null)
        {
            for (int i = 0; i < sheet.Length; i += 3)
                if ((sheet[i + 1] + 1) * Side <= b.Width && (sheet[i + 2] + 1) * Side <= b.Height)
                    to["k" + sheet[i]] = Read(b, sheet[i + 1] * Side, sheet[i + 2] * Side);
            int[] same = sheet == Cards ? Backs : sheet == Runes ? Common : new int[0];
            for (int i = 0; i < same.Length; i += 2)
                to[(sheet == Cards ? "-card " : "-rune ") + same[i] + " " + same[i + 1]] = Read(b, same[i] * Side, same[i + 1] * Side);
        }
        else if (b.Width >= Side && b.Height >= Side) to[Key(name)] = Read(b, 0, 0);
    }

    // The game comes with a tool that opens its packs. It writes beside itself, so it gets a folder of its own with a link to the packs;
    // later packs hold the newer pictures and write over the older ones.
    void WithTool(List<string> names, SortedDictionary<string, byte[]> to)
    {
        string work = Path.Combine(Path.GetTempPath(), "ModKitty-icons-" + Process.GetCurrentProcess().Id), link = Path.Combine(work, "resources"); Directory.CreateDirectory(work);
        try
        {
            File.Copy(Tool, Path.Combine(work, "ResourceExtractor.exe")); File.WriteAllLines(Path.Combine(work, "filelist.txt"), names.ToArray(), Encoding.ASCII);
            Run("cmd.exe", "/c mklink /J \"" + link + "\" \"" + Path.Combine(game, "resources") + "\"", work, 10000);
            if (!Directory.Exists(link)) throw new IOException("no link to the game's packs");
            Run(Path.Combine(work, "ResourceExtractor.exe"), ". out", work, 120000);
            byte[] count = to[Numbers] = new byte[Side * Side * 4];
            foreach (string n in names)
            {
                string f = Path.Combine(work, "out", n.Replace('/', '\\'));
                if (!File.Exists(f)) continue;
                if (Array.IndexOf(Lists, n) >= 0) Count(File.ReadAllText(f), count);
                else using (FileStream picture = File.OpenRead(f)) Add(n, picture, to);
            }
        }
        finally
        {
            // The link first and by itself, so that nothing behind it can be touched.
            try { if (Directory.Exists(link)) Directory.Delete(link, false); if (!Directory.Exists(link)) Directory.Delete(work, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
    static void Run(string program, string arguments, string folder, int most)
    {
        ProcessStartInfo s = new ProcessStartInfo(program, arguments);
        s.WorkingDirectory = folder;
        s.UseShellExecute = false;
        s.CreateNoWindow = true;
        s.RedirectStandardInput = s.RedirectStandardOutput = true;
        using (Process p = Process.Start(s))
        {
            p.OutputDataReceived += delegate { }; p.BeginOutputReadLine();   // or it would wait for a reader
            try { for (int i = 0; i < 20; i++) p.StandardInput.WriteLine(); p.StandardInput.Close(); } catch (IOException) { }   // it asks for Enter now and then
            if (!p.WaitForExit(most)) { p.Kill(); p.WaitForExit(); throw new TimeoutException(Path.GetFileName(program) + " did not finish"); }
        }
    }
}
