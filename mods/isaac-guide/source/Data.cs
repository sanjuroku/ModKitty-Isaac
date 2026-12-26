// Item texts, achievements and saves of The Binding of Isaac: Repentance+. Read only, except for the small mod put into the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// Names and explanations from the installed mod "External Item Descriptions". Keys: c1 item, t1 trinket, k1 card or rune, p1 pill.
class ItemTexts
{
    public readonly Dictionary<string, string[]> All = new Dictionary<string, string[]>();
    static readonly Dictionary<string, string> Lists = new Dictionary<string, string>
    {
        { "collectibles", "c" }, { "repCollectibles", "c" }, { "trinkets", "t" }, { "repTrinkets", "t" },
        { "cards", "k" }, { "repCards", "k" }, { "pills", "p" }, { "repPills", "p" }
    };

    // "folder" is that of the mod External Item Descriptions, or "".
    public ItemTexts(string folder)
    {
        if (folder == "") return;
        root = folder;
        foreach (string part in new[] { "ab+", "rep", "rep+" })   // later parts correct earlier ones
        {
            string file = Path.Combine(root, "descriptions", part, "zh_cn.lua");
            if (File.Exists(file)) { string[] lines = File.ReadAllLines(file, Encoding.UTF8); Load(lines, All); LoadMore(lines); }
            file = Path.Combine(root, "descriptions", part, "en_us.lua"); if (File.Exists(file)) Load(File.ReadAllLines(file, Encoding.UTF8), english);
            file = Path.Combine(root, "descriptions", part, "transformations.lua");
            if (File.Exists(file))
                foreach (Match m in Regex.Matches(File.ReadAllText(file, Encoding.UTF8), @"\[""(5\.\d+\.\d+)""\]\s*=\s*""([\d,]+)"""))
                    forms[KeyOf(m.Groups[1].Value)] = m.Groups[2].Value;
        }
        LoadPools(Path.Combine(root, "features", "eid_xmldata_rep+.lua"));
    }

    readonly Dictionary<string, string[]> english = new Dictionary<string, string[]>();
    public string English(string key) { string[] t; return english.TryGetValue(key, out t) ? t[0] : ""; }
    // Signs and spaces do not matter, so "moms knife" finds "Mom's Knife".
    static string Letters(string s) { return Regex.Replace(s, @"[^\w]", ""); }
    public bool IsEnglish(string key, string search) { string s = Letters(search); return s.Length > 1 && Letters(English(key)).IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0; }

    // ---- The details of one item ----

    public string Root { get { return root; } }
    readonly string root;
    readonly Dictionary<string, string> forms = new Dictionary<string, string>();
    readonly Dictionary<string, Dictionary<string, string>> extra = new Dictionary<string, Dictionary<string, string>>();   // list -> key -> text
    readonly List<string> poolNames = new List<string>(), formNames = new List<string>();
    readonly Dictionary<int, List<int>> pools = new Dictionary<int, List<int>>();
    // The lists with changes by another item: its number, and the kind of the keys in it.
    static readonly string[,] Partners =
    {
        { "carBattery", "c356", "c" }, { "BFFSSynergies", "c247", "c" }, { "bookOfVirtuesWisps", "c584", "c" }, { "bookOfBelialBuffs", "", "c" },
        { "bingeEaterBuffs", "c664", "c" }, { "tarotClothBuffs", "c451", "k" }
    };

    // What "Birthright" does, in the order of the game's characters.
    readonly List<string[]> birthright = new List<string[]>();
    const string Birthright = "c619";

    static string KeyOf(string id)
    {
        string[] p = id.Split('.'); return (p[1] == "100" ? "c" : p[1] == "350" ? "t" : p[1] == "300" ? "k" : "p") + p[2];
    }
    void LoadMore(string[] lines)
    {
        Regex list = new Regex(@"^\s*(?:local\s+)?(?:EID\.descriptions\[languageCode\]\.)?(\w+)\s*=\s*\{(.*)$"),
            entry = new Regex(@"^\s*\[(?:""(5\.\d+\.\d+)""|(\d+))\]\s*=\s*(\{.*?\}|""(?:\\.|[^""\\])*"")\s*,?\s*(--.*)?$");
        string name = null;
        foreach (string line in lines)
        {
            Match m = Regex.Match(line, @"\.transformations\[(\d+)\]\s*=\s*""([^""]*)""");
            if (m.Success) { int i = int.Parse(m.Groups[1].Value) - 1; while (formNames.Count <= i) formNames.Add(""); formNames[i] = m.Groups[2].Value.TrimEnd('！'); continue; }
            m = list.Match(line);
            if (m.Success)
            {
                name = m.Groups[1].Value;
                if (name.StartsWith("rep"))
                    name = char.ToUpperInvariant(name[3]) == 'B' && name.StartsWith("repBFFS") ? name.Substring(3)
                        : char.ToLowerInvariant(name[3]) + name.Substring(4);
                continue;
            }
            if (line.StartsWith("}")) { name = null; continue; }
            if (name == "birthright")
            {
                m = Regex.Match(line, @"^\s*\{""([^""]*)"",\s*""[^""]*"",\s*""((?:\\.|[^""\\])*)""\}");
                if (m.Success) birthright.Add(new[] { m.Groups[1].Value, Plain(m.Groups[2].Value) });
                continue;
            }
            if (name == "itemPoolNames") { foreach (Match w in Regex.Matches(line, @"""([^""]*)""")) poolNames.Add(w.Groups[1].Value); continue; }
            if (name == "transformations") { m = Regex.Match(line, @"^\s*""([^""]*)"""); if (m.Success) formNames.Add(m.Groups[1].Value.TrimEnd('！', '？', '!', '?')); continue; }
            if (name == null || !(m = entry.Match(line)).Success) continue;
            string kind = "c"; for (int i = 0; i < Partners.GetLength(0); i++) if (Partners[i, 0] == name) kind = Partners[i, 2];
            string key = m.Groups[1].Success ? KeyOf(m.Groups[1].Value) : kind + m.Groups[2].Value, text = Value(m.Groups[3].Value);
            if (name == "conditions") { if (!m.Groups[4].Value.Contains("(Greed)")) continue; }
            Dictionary<string, string> d; if (!extra.TryGetValue(name, out d)) extra[name] = d = new Dictionary<string, string>();
            if (text != "") d[key] = text;
        }
    }
    // "text", or { old number, new number }
    static string Value(string s)
    {
        List<string> parts = new List<string>();
        foreach (Match m in Regex.Matches(s, @"""((?:\\.|[^""\\])*)""|-?[\d.]+"))
        {
            parts.Add(m.Value[0] == '"' ? Plain(m.Groups[1].Value) : m.Value);
            if (m.Value[0] == '"' && s[0] == '"') break;
        }
        return parts.Count == 0 ? "" : parts.Count == 1 ? parts[0].Replace("{1}", "") : "数值 " + parts[0] + " → " + parts[1];
    }
    void LoadPools(string file)
    {
        if (!File.Exists(file)) return;
        bool on = false; int n = 0;
        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            if (line.StartsWith("EID.XMLItemPools")) on = true; else if (on && line.StartsWith("}")) break;
            if (!on) continue;
            // The last three greed pools stand in another order than their names.
            int at = line.Contains("-- greedCurse") ? 21 : line.Contains("-- greedDevil") ? 19 : line.Contains("-- greedAngel") ? 20 : n;
            foreach (Match m in Regex.Matches(line, @"\{(\d+), [\d.]+\}"))
            {
                int id = int.Parse(m.Groups[1].Value);
                List<int> l;
                if (!pools.TryGetValue(id, out l)) pools[id] = l = new List<int>();
                if (!l.Contains(at)) l.Add(at);
            }
            n++;
        }
    }

    // The text of a click-free row. "who" is the game's number of the character, or -1.
    public string Short(string key, int who)
    {
        return key != Birthright ? Text(key) : who >= 0 && who < birthright.Count ? birthright[who][0] + "：" + birthright[who][1].Replace("\n", "；")
            : Text(key) + "，点开看每个角色";
    }

    // A text the other mod wrote for this moment. Other items are named in it by their numbers.
    public string Live(string text)
    {
        text = Regex.Replace(text, @"\{\{Name(?:Only)?(?:(5\.\d+\.\d+)|([CTKP])(\d+))\}\}", delegate(Match m)
        {
            return Name(m.Groups[1].Success ? KeyOf(m.Groups[1].Value) : m.Groups[2].Value.ToLowerInvariant() + m.Groups[3].Value, "");
        });
        return Regex.Replace(Plain(text), @"\n{2,}", "\n");
    }

    // Items of other mods, as the small mod in the game tells them. Their numbers change with the mods that are on.
    public class Extra { public string Picture = "", Mod = "", Link = ""; }
    public readonly Dictionary<string, Extra> Extras = new Dictionary<string, Extra>();
    public void Take(object[] list, string mods)
    {
        foreach (string k in Extras.Keys) { All.Remove(k); this.english.Remove(k); } Extras.Clear();
        List<string> folders = new List<string>();
        if (list.Length > 0 && Directory.Exists(mods))
            foreach (string f in Directory.GetDirectories(mods)) if (!File.Exists(Path.Combine(f, "disable.it"))) folders.Add(f);
        foreach (object o in list)
        {
            Dictionary<string, object> d = (Dictionary<string, object>)o;
            object v;
            string key = (string)d["k"], english = Convert.ToString(d["n"]), name = d.TryGetValue("t", out v) && v != null ? Plain((string)v) : "",
                text = d.TryGetValue("d", out v) && v != null ? Live((string)v) : "";
            if (All.ContainsKey(key)) continue;
            Extra x = new Extra(); Extras[key] = x; All[key] = new[] { name != "" ? name : english, text }; this.english[key] = new[] { english };
            if (!d.TryGetValue("g", out v) || v == null) continue;
            foreach (string folder in folders)
            {
                foreach (string part in Directory.GetDirectories(folder, "resources*")) { string f = Path.Combine(part, ((string)v).Replace('/', '\\')); if (File.Exists(f)) x.Picture = f; }
                if (x.Picture == "") continue;
                string about = Path.Combine(folder, "metadata.xml");
                if (File.Exists(about))
                {
                    string s = File.ReadAllText(about, Encoding.UTF8);
                    x.Mod = System.Net.WebUtility.HtmlDecode(Regex.Match(s, "<name>(.*?)</name>", RegexOptions.Singleline).Groups[1].Value.Trim());
                    x.Link = Regex.Match(s, @"<id>(\d+)</id>").Groups[1].Value;
                }
                break;
            }
        }
    }

    // How many items of each transformation the character has had.
    public Dictionary<int, int> Count(IEnumerable<KeyValuePair<string, int>> items)
    {
        Dictionary<int, int> r = new Dictionary<int, int>(); string s;
        foreach (KeyValuePair<string, int> i in items)
            if (forms.TryGetValue(i.Key, out s))
                foreach (string f in s.Split(',')) { int n; r.TryGetValue(int.Parse(f), out n); r[int.Parse(f)] = n + i.Value; }
        return r;
    }

    // Everything known about an item, one line for each point. "live": the text of this moment; "had": null while nothing is known about the run.
    public string Details(string key, int who, string live, Dictionary<int, int> had)
    {
        List<string> r = new List<string>(); string s = live != "" ? live : key == Birthright && who >= 0 ? Short(key, who) : Text(key); if (s != "") r.Add(s);
        if (key == Birthright && who < 0)
            for (int i = 0; i < birthright.Count; i++)
            {
                int same = birthright.FindIndex(delegate(string[] b) { return b[1] == birthright[i][1]; });
                if (same == i) r.Add(birthright[i][0] + "：" + birthright[i][1].Replace("\n", "；"));
            }
        int id = int.Parse(key.Substring(1)); bool item = key[0] == 'c'; List<string> l = new List<string>();
        List<int> p;
        if (item && pools.TryGetValue(id, out p)) foreach (int i in p) if (i < poolNames.Count && !l.Contains(poolNames[i])) l.Add(poolNames[i]);
        if (l.Count > 0) r.Add("道具池：" + string.Join("、", l.ToArray()));
        l.Clear();
        if (forms.TryGetValue(key, out s))
            foreach (string f in s.Split(','))
            {
                int i = int.Parse(f);
                if (i >= formNames.Count || formNames[i] == "") continue;
                int n = 0;
                if (had != null) had.TryGetValue(i, out n);
                l.Add(formNames[i] + (had == null || i == Adult ? "" : n >= 3 ? "（已变身）" : "（" + n + "/3）"));
            }
        if (l.Count > 0) r.Add("算进变身：" + string.Join("、", l.ToArray()));
        Dictionary<string, string> d;
        for (int i = 0; i < Partners.GetLength(0); i++)
            if (extra.TryGetValue(Partners[i, 0], out d) && d.TryGetValue(key, out s) && !Has(live, s))
                r.Add((Partners[i, 1] == "" ? "犹大有长子名分时" : "有" + Name(Partners[i, 1], "") + "时") + "：" + s.Replace("\n", "；"));
        if (extra.TryGetValue("conditions", out d) && d.TryGetValue(key, out s) && !Has(live, s)) r.Add("贪婪模式：" + s.Replace("\n", "；"));
        return string.Join("\n", r.ToArray());
    }

    const int Adult = 14;   // comes from pills, which are not counted
    // The other mod numbers the transformations in its own way. Here are its numbers in the order of the game's.
    static readonly int[] FormOf = { 1, 3, 2, 10, 8, 5, 6, 4, 9, 7, 12, 14, 13, 15 };
    public static int Form(int game) { return game >= 0 && game < FormOf.Length ? FormOf[game] : -1; }
    static bool Has(string live, string text) { return live != "" && live.Contains(text); }

    static void Load(string[] lines, Dictionary<string, string[]> to)
    {
        const string Word = "\"((?:\\\\.|[^\"\\\\])*)\"";
        Regex list = new Regex(@"^\s*(?:local\s+)?(?:EID\.descriptions\[languageCode\]\.)?(\w+)\s*=\s*\{\s*$");
        Regex entry = new Regex(@"^\s*(?:\[\d+\]\s*=\s*)?\{\s*""(\d+)""\s*,\s*" + Word + @"\s*,\s*" + Word);
        string kind = null;
        foreach (string line in lines)
        {
            Match m = list.Match(line);
            if (m.Success) { Lists.TryGetValue(m.Groups[1].Value, out kind); if (!Lists.ContainsKey(m.Groups[1].Value)) kind = null; continue; }
            if (line.StartsWith("}")) kind = null;
            if (kind == null || !(m = entry.Match(line)).Success) continue;
            to[kind + m.Groups[1].Value] = new[] { Plain(m.Groups[2].Value), Plain(m.Groups[3].Value) };
        }
    }

    // Icons like {{Heart}} stand beside a word that says the same.
    static string Plain(string s)
    {
        s = Regex.Replace(s, @"\{\{Quality(\d)\}\}", "$1"); s = Regex.Replace(s, @"\{\{[^}]*\}\}", "").Replace("\\\"", "\"").Replace("#", "\n");
        return Regex.Replace(s, @"[ \t]+", " ").Replace("\n ", "\n").Trim();
    }

    public string Name(string key, string other) { string[] t; return All.TryGetValue(key, out t) && t[0] != "" ? t[0] : other; }
    public string Text(string key) { string[] t; return All.TryGetValue(key, out t) ? t[1] : ""; }
}

class Achievement
{
    public int Id, Who = -1;        // Who: character 0-33, tainted ones from 17
    public string Prize, What, Key = "";      // Key: the item, if the prize is one. What: a goal for a character, otherwise the condition
}

class Achievements
{
    public readonly List<Achievement> All = new List<Achievement>();
    public static readonly string[] People = { "以撒", "抹大拉", "该隐", "犹大", "???", "夏娃", "参孙", "阿撒泻勒", "拉撒路", "伊甸", "游魂", "莉莉丝", "店主", "亚玻伦", "遗骸", "伯大尼", "雅各和以扫" };

    public static string Person(int who) { return who < 17 ? People[who] : "堕化" + (who == 33 ? "雅各" : People[who - 17]); }

    // From the game's numbers, where second forms count as the same character.
    public static int FromGame(int type)
    {
        if (type >= 21 && type <= 37) return type - 4;
        switch (type)
        {
            case 11: return 8; case 12: return 3; case 13: return 11; case 14: return 12; case 15: return 13; case 16: case 17: return 14;
            case 18: return 15; case 19: case 20: return 16; case 38: return 25; case 39: return 33; case 40: return 31;
        }
        return type >= 0 && type <= 10 ? type : -1;
    }

    public Achievements(string file, ItemTexts texts)
    {
        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == ';') continue;
            string[] p = line.Split('|');
            Achievement a = new Achievement(); a.Id = int.Parse(p[0]); a.What = p[3]; if (p[2] != "") a.Who = int.Parse(p[2]);
            if (p[1][0] == '=') a.Key = p[1].Substring(1); a.Prize = p[1][0] == '=' ? texts.Name(p[1].Substring(1), p[1].Substring(1)) : p[1];
            All.Add(a);
        }
    }

    public Achievement Of(int who, string goal) { return All.Find(delegate(Achievement a) { return a.Who == who && a.What == goal; }); }
}

// The game's own save: one byte for every achievement.
class Unlocked
{
    readonly byte[] data;
    public int Count;

    public Unlocked(byte[] b)
    {
        if (b.Length < 40 || Encoding.ASCII.GetString(b, 0, 13) != "ISAACNGSAVE10" || BitConverter.ToInt32(b, 20) != 1) throw new InvalidDataException("another kind of save");
        int n = BitConverter.ToInt32(b, 28);
        if (n < 600 || n > 2000 || 32 + n > b.Length) throw new InvalidDataException("damaged save");
        data = new byte[n]; Array.Copy(b, 32, data, 0, n);
        for (int i = 1; i < n; i++) if (data[i] != 0) Count++;
    }
    public bool Has(int id) { return id > 0 && id < data.Length && data[id] != 0; }

    // Without the Steam Cloud the saves are in "local", the game's folder in the documents.
    const string Cloud = "rep+persistentgamedata*.dat", Local = "*persistentgamedata*.dat";
    public static string Pattern(string folder) { return folder != null && Path.GetFileName(folder) == "remote" ? Cloud : Local; }
    public static string Folder(string local)
    {
        string cloud = CloudFolder(), a = Newest(cloud, Cloud), b = Newest(local, Local);
        if (b == null) return cloud;
        return a == null || File.GetLastWriteTimeUtc(b) > File.GetLastWriteTimeUtc(a) ? local : cloud;
    }
    public static string Steam() { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; }
    static string CloudFolder()
    {
        string steam = Steam();
        if (steam == null) return null;
        string best = null; DateTime time = DateTime.MinValue;
        string all = Path.Combine(steam.Replace('/', '\\'), "userdata");
        if (!Directory.Exists(all)) return null;
        foreach (string user in Directory.GetDirectories(all))
        {
            string d = Path.Combine(user, @"250900\remote"), f = Newest(d, "rep+persistentgamedata*.dat");
            if (f != null && File.GetLastWriteTimeUtc(f) > time) { best = d; time = File.GetLastWriteTimeUtc(f); }
        }
        return best;
    }

    // The game writes all three saves when it starts, the unused ones too. Of those written together the one with the most counts.
    public static Unlocked Played(string folder, string pattern)
    {
        string newest = Newest(folder, pattern); DateTime from = File.GetLastWriteTimeUtc(newest).AddSeconds(-10); Unlocked best = new Unlocked(Host.Read(newest));
        foreach (string f in Directory.GetFiles(folder, pattern))
        {
            if (f == newest || File.GetLastWriteTimeUtc(f) < from) continue;
            try { Unlocked u = new Unlocked(Host.Read(f)); if (u.Count > best.Count) best = u; } catch (InvalidDataException) { }
        }
        return best;
    }

    public static string Newest(string folder, string pattern)
    {
        if (folder == null || !Directory.Exists(folder)) return null;
        string best = null;
        foreach (string f in Directory.GetFiles(folder, pattern)) if (best == null || File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(best)) best = f;
        return best;
    }
}

// The small mod inside the game that writes down what the player carries.
static class GameMod
{
    public const string Name = "modkitty-overlay", Reader = "modkitty-commands";
    // True: put in or renewed just now, so the game must be started again.
    public static bool Install(string from, string game) { return Install(from, game, Reader) | Install(from, game, Name); }
    static bool Install(string from, string game, string name)
    {
        string source = Path.Combine(from, "game-mod", name), target = Path.Combine(game, "mods", name);
        bool isNew = !File.Exists(Path.Combine(target, "main.lua"));   // an older one goes on working until the next start
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            string there = Path.Combine(target, Path.GetFileName(file));
            if (File.Exists(there) && File.ReadAllText(there) == File.ReadAllText(file)) continue;
            File.Copy(file, there, true);
        }
        return isNew;
    }
}
