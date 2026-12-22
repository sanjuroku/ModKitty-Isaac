// The ticks and choices the user made.
using System.Collections.Generic;
using System.IO;
using System.Text;

// Kept outside the mod's folder, because an update replaces that folder.
class Notes
{
    readonly string file;
    readonly HashSet<string> ticks = new HashSet<string>();
    readonly Dictionary<string, string> values = new Dictionary<string, string>();
    public const int Width = 390, Height = 560;
    public int X = int.MinValue, Y, Wide = Width, Tall = Height;   // the size is the one at a scale of 100 %
    public bool Folded, All, ReadOnly;

    public Notes(string file)
    {
        this.file = file;
        if (file == null || !File.Exists(file)) return;
        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            string[] p = line.Split('\t');
            if (p.Length == 3 && p[0] == "at") { int.TryParse(p[1], out X); int.TryParse(p[2], out Y); }
            else if (p.Length == 3 && p[0] == "size") ReadSize(p, ref Wide, ref Tall);
            else if (p.Length == 3 && p[0] == "view") { Folded = p[1] == "1"; All = p[2] == "1"; }
            else if (p.Length == 2 && p[0] == "tick") ticks.Add(p[1]);
            else if (p.Length == 3 && p[0] == "set") values[p[1]] = p[2];
        }
    }

    public static void ReadSize(string[] p, ref int wide, ref int tall)
    {
        int w, h; if (int.TryParse(p[1], out w) && int.TryParse(p[2], out h)) { wide = System.Math.Max(280, System.Math.Min(4000, w)); tall = System.Math.Max(220, System.Math.Min(4000, h)); }
    }

    public bool Has(string key) { return ticks.Contains(key); }
    public void Toggle(string key) { if (!ticks.Remove(key)) ticks.Add(key); Save(); }

    public string Get(string key, string other) { string v; return values.TryGetValue(key, out v) ? v : other; }
    public int Number(string key, int other) { int v; return int.TryParse(Get(key, ""), out v) ? v : other; }
    public void Set(string key, string value) { values[key] = value; Save(); }

    public void Save()
    {
        if (file == null || ReadOnly) return;
        List<string> lines = new List<string>();
        lines.Add("at\t" + X + "\t" + Y);
        lines.Add("size\t" + Wide + "\t" + Tall);
        lines.Add("view\t" + (Folded ? 1 : 0) + "\t" + (All ? 1 : 0));
        foreach (string t in ticks) lines.Add("tick\t" + t);
        foreach (KeyValuePair<string, string> v in values) lines.Add("set\t" + v.Key + "\t" + v.Value);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllLines(file + ".new", lines.ToArray(), Encoding.UTF8);
        if (File.Exists(file)) File.Replace(file + ".new", file, null); else File.Move(file + ".new", file);
    }
}
