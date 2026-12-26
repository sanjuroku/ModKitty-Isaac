// Guide window for "The Binding of Isaac: Repentance+": items, routes, achievements, item search.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class Program
{
    [STAThread]
    static int Main(string[] args) { return Host.Run(args, "isaac-guide", new[] { "isaac-ng" }, delegate(Host h) { return new IsaacGuide(h); }); }
}

class Goal
{
    public string Id, Name;
    public Goal(string id, string name) { Id = id; Name = name; }
}

class IsaacGuide : Guide
{
    static readonly Goal[] Goals =
    {
        new Goal("heart", "妈妈的心"), new Goal("rush", "Boss Rush"), new Goal("hush", "死寂"), new Goal("isaac", "以撒"), new Goal("blue", "???"),
        new Goal("satan", "撒旦"), new Goal("lamb", "羔羊"), new Goal("mega", "超级撒旦"), new Goal("void", "精神错乱"), new Goal("mother", "母亲"),
        new Goal("beast", "祸兽"), new Goal("home", "解锁堕化角色"), new Goal("greed", "贪婪"), new Goal("greedier", "更贪婪")
    };
    static readonly string[] Forms = { "嗝屁猫", "别西卜", "蘑菇头", "撒拉弗", "鲍勃", "嗑药", "好的妈妈", "连体", "利维坦", "拉了", "书虫", "成人", "蜘蛛宝宝", "肆意践踏" };
    const int Polaroid = 327, Negative = 328, Key1 = 238, Key2 = 239, DadsKey = 175, Knife1 = 626, Knife2 = 627, Note = 668, RedKey = 580, CrackedKey = 78;

    ItemTexts texts;
    Achievements achievements;
    readonly string wiki;
    string dataFolder, saveFolder;
    readonly string dataOption, saveOption;   // the stand-ins of a test
    readonly Places places;
    DateTime nextPlaces;
    bool toldSaves;
    readonly bool restart;
    readonly string modFolder, settings; readonly DateTime started;   // a run written before the game started is an old one
    bool modsOff;
    readonly string game, here; readonly Workshop workshop;
    readonly Commands commands;
    readonly Icons icons;
    readonly Watch watch;   // used while the small mod in the game is silent
    Unlocked unlocked;
    Dictionary<string, object> run;
    string runStamp = "", saveStamp = "";
    readonly Silence silence;   // why nothing comes from the game
    int person = -1, group, goal;   // the person looked at; follows the game until another one is chosen
    bool follow = true;

    public IsaacGuide(Host h)
    {
        string game = h.GameFolder;
        if (!Directory.Exists(Path.Combine(game, "mods"))) throw new InvalidDataException("no mods folder");
        here = h.Here; this.game = game; texts = new ItemTexts(Workshop.Folder(game)); workshop = new Workshop(game, Path.Combine(h.Here, "Subscribe.exe"));
        achievements = new Achievements(Path.Combine(h.Here, "achievements.txt"), texts);
        places = new Places(game);
        dataOption = h.Option("data", "");
        saveOption = h.Option("saves", "");
        dataFolder = dataOption != "" ? dataOption : places.Data(GameMod.Name);
        saveFolder = saveOption != "" ? saveOption : Unlocked.Folder(places.Save);
        wiki = h.Option("wiki", "huiji");
        modFolder = h.Option("mod", Path.Combine(places.Root, @"mods\modkitty-overlay"));
        settings = h.Option("settings", Path.Combine(places.Save, "options.ini"));
        started = h.Game == null || h.Option("data", "") != "" ? DateTime.MinValue : h.Game.StartTime.ToUniversalTime();
        if (h.Option("shot", "") == "" && h.Option("data", "") == "") restart = GameMod.Install(h.Here, places.Root);
        bool real = h.Option("shot", "") == "" && h.Option("data", "") == "";
        silence = new Silence(places, game, h.Option("gamelog", real ? Path.Combine(Path.GetDirectoryName(settings), "log.txt") : ""), started);
        Trace.On = real;
        if (real) Trace.Start(h.Here, game, places, settings, modFolder, saveFolder, texts.Root);
        commands = new Commands(h.Option("commands", places.Data(GameMod.Reader)), h.Number("part", 0)); 
        icons = new Icons(h.Option("icons", Path.GetFullPath(Path.Combine(h.Here, @"..\..\mod-data\isaac-icons.bin"))), game, texts.Root);
        icons.Pictures = delegate(string k) { ItemTexts.Extra x; return texts.Extras.TryGetValue(k, out x) ? x.Picture : ""; };
        if ((h.Option("shot", "") == "" && h.Option("data", "") == "") || h.Option("make", "") != "") icons.Start();
        watch = new Watch(h.Game, icons, h.Option("picture", ""), Path.Combine(game, "mods"));
        opened = h.Option("open", "");
        console = h.Number("console", 0) == 1;
        goal = h.Number("goal", 0);
        group = h.Number("group", 0);
    }

    public override string[] Tabs { get { return new[] { "道具", "路线", "成就", "工具" }; } }
    public override string Title { get { return "以撒助手"; } }
    public override string Toggle(int tab) { return tab == 0 ? modsOff || !Live ? null : (Notes.All ? "隐藏身上道具的说明" : "显示身上道具的说明") : tab == 2 ? (Notes.All ? "只看没解锁的" : "显示已解锁的") : null; }
    public override bool CanSearch(int tab) { return tab == 3; }
    public override string SearchHint(int tab) { return Console ? "道具名、编号，或完整的指令" : "搜索"; }
    public override bool Late { get { return restart && !modsOff; } }
    public override string State
    {
        get
        {
            if (restart && !modsOff) return "请重启一次游戏，才能显示身上的道具";
            if (run == null)
                return (modsOff ? watch.Ready && Screen ? "mod 已关 · 看屏幕认道具" : "mod 已关 · 没有实时数据" : silence.Why != "" ? "没收到游戏里的数据" : "没有进行中的游戏")
                    + (unlocked == null ? "" : " · 成就 " + unlocked.Count + "/" + achievements.All.Count);
            int who = Achievements.FromGame(Int("char"));
            return Join(who < 0 ? "" : Achievements.Person(who), Convert.ToString(run["floor"]), Int("minutes") + " 分钟");
        }
    }

    // Two switches on the first page. The one for the screen is kept apart for playing with the game's mods turned off,
    // so that a test alone does not change what happens online.
    string ScreenKey { get { return modsOff ? "screen-online" : "screen-alone"; } }
    bool Screen { get { return Notes.Get(ScreenKey, modsOff ? "1" : "0") == "1"; } }
    bool Live { get { return Notes.Get("live", "1") == "1"; } }
    void Switches(Page p)
    {
        List<string> names = new List<string>(); names.Add("看屏幕认道具：" + (Screen ? "开" : "关")); if (!modsOff) names.Add("实时读取道具：" + (Live ? "开" : "关"));
        Row r = p.Choose(names.ToArray(), -1, delegate(int i) { if (i == 0) Notes.Set(ScreenKey, Screen ? "0" : "1"); else Notes.Set("live", Live ? "0" : "1"); });
        r.On = delegate(int i) { return i == 0 ? Screen : Live; }; r.Stay = true;
        r.Hint =
            "屏幕识别如何认出道具\n1. 每两秒截一次游戏窗口那一块画面。\n2. 拿 900 多个道具和饰品，以及魂石、特殊卡牌的图标，在画面上逐个位置比对颜色和形状（图像匹配）。先用几个亮点和暗点快速排除，剩下的再细比，相似度到 92% 才显示。\n3. 认出是哪个之后，从已安装的 External Item Descriptions 里找中文说明。\n\n"
            + "数据处理\n识别不联网，全部在本机计算。截图只放在内存里，比完就丢，不存盘也不上传。不读取游戏的内存，也不改游戏。\n\n太暗、被挡住或长得很像的，可能认错或认不出。";
    }

    int Int(string key) { return Convert.ToInt32(run[key]); }
    bool Bool(string key) { object v; return run.TryGetValue(key, out v) && v is bool && (bool)v; }
    object[] List(string key) { object v; return run != null && run.TryGetValue(key, out v) && v is object[] ? (object[])v : new object[0]; }

    static string Stamp(string file) { return file == null ? "" : file + File.GetLastWriteTimeUtc(file).Ticks; }

    // The game marks a mod that is turned off with a file in its folder; all of them can be off in its settings.
    bool ModsOff() { return File.Exists(Path.Combine(modFolder, "disable.it")) || (File.Exists(settings) && Host.ReadText(settings).Contains("EnableMods=0")); }

    // Until something is found, the game may still make the folders.
    void FindPlaces()
    {
        if ((run != null && unlocked != null) || DateTime.UtcNow < nextPlaces) return;
        nextPlaces = DateTime.UtcNow.AddSeconds(5);
        if (run == null && dataOption == "") dataFolder = places.Data(GameMod.Name);
        if (unlocked != null || saveOption != "") return;
        saveFolder = Unlocked.Folder(places.Save);
        if (toldSaves || Unlocked.Newest(saveFolder, Unlocked.Pattern(saveFolder)) != null) return;
        toldSaves = true;
        Trace.Write("no saves of the game found; Steam: " + (Unlocked.Steam() ?? "not found") + "; local: " + places.Save);
    }

    // Each change of what the window goes by.
    string toldState = "";
    void Tell()
    {
        string state = "mods " + (modsOff ? "off" : "on") + (restart ? ", the game must be started again" : "") + "; run " + (run == null ? "none" : "yes")
            + "; data " + (runStamp == "" ? "none since the game started" : "read from " + dataFolder) + "; saves " + (unlocked == null ? "none" : "read from " + saveFolder)
            + "; screen " + (Screen ? "on" : "off") + ", " + (watch.Ready ? "ready" : "not ready") + "; live " + (Live ? "on" : "off");
        if (state == toldState) return;
        toldState = state;
        Trace.Write(state);
    }

    public override bool Look()
    {
        bool changed = commands.Look(), off = ModsOff(); if (off != modsOff) { modsOff = off; changed = true; }
        FindPlaces();
        string pattern = Unlocked.Pattern(saveFolder);
        string f = Unlocked.Newest(saveFolder, pattern), s = Stamp(f);
        if (s != saveStamp && f != null) { unlocked = Unlocked.Played(saveFolder, pattern); saveStamp = s; changed = true; }
        f = Unlocked.Newest(dataFolder, "save*.dat"); s = Stamp(f);
        if (s != runStamp && f != null && File.GetLastWriteTimeUtc(f) >= started)
        {
            Dictionary<string, object> r = Host.Json(Host.ReadText(f));
            run = Convert.ToInt32(r["run"]) == 1 && !r.ContainsKey("error") ? r : null;
            runStamp = s; changed = true;
            silence.Heard(r.ContainsKey("error") ? Convert.ToString(r["error"]) : "");
            if (run != null && run.ContainsKey("quality"))
            {
                quality = Convert.ToString(run["quality"]); charges.Clear(); foreach (object o in List("charges")) charges[Convert.ToInt32(((object[])o)[0])] = Convert.ToInt32(((object[])o)[1]);
            }
            if (run != null && run.ContainsKey("others"))
            {
                object[] l = List("others");
                StringBuilder b = new StringBuilder();
                foreach (object o in l) foreach (KeyValuePair<string, object> v in (Dictionary<string, object>)o) b.Append(v.Value).Append('|');
                if (b.ToString() != others) { others = b.ToString(); texts.Take(l, Path.GetDirectoryName(modFolder)); icons.Forget(); }
            }
            if (run != null && run.ContainsKey("ran")) commands.Hear(Convert.ToInt64(run["ran"]), Convert.ToString(run["answer"]), run.ContainsKey("trouble") ? Convert.ToString(run["trouble"]) : "");
            if (run != null && follow) person = Achievements.FromGame(Int("char"));
        }
        if (person < 0) person = 0;
        if (run == null && !modsOff && !restart && silence.Look()) changed = true;
        if (icons.Look() | watch.Look(Screen, modsOff) | workshop.Look()) changed = true;
        if (texts.Root == null && Workshop.Folder(game) != "")   // it has just been subscribed to
        {
            texts = new ItemTexts(Workshop.Folder(game)); achievements = new Achievements(Path.Combine(here, "achievements.txt"), texts); icons.Use(texts.Root); others = runStamp = ""; changed = true;
        }
        Tell();
        return changed;
    }

    public override void Build(Page p, int tab)
    {
        Missing(p);
        if (tab == 0) Items(p); else if (tab == 1) Routes(p); else if (tab == 2) Unlocks(p); else if (Console) Cheats(p); else Find(p);
    }

    // Cheats change the game a lot, so they are folded up at every start and take the place of the search only while they are open.
    bool console;
    bool Console { get { return console && !modsOff; } }
    void Cheats(Page p)
    {
        p.Add("控制台（作弊）", "", "收起").Click = delegate { console = false; };
        commands.Build(p, restart || (run != null && !run.ContainsKey("reads")) ? "游戏里的小 mod 更新了，重启一次游戏后才能点" : run == null ? "开始一局游戏后才能点" : "", Search, texts, Rank);
    }
    void Folded(Page p)
    {
        Row r = p.Add("控制台（作弊）", modsOff ? "关了 mod 不能用" : "会大幅影响游戏体验", modsOff ? "" : "展开"); if (!modsOff) r.Click = delegate { console = true; };
    }

    // On every page, until it is there or put off.
    void Missing(Page p)
    {
        if (texts.Root != null || workshop.Later) return;
        int at = p.Rows.Count; if (workshop.Busy) { p.Add("正在通过 Steam 订阅和下载……"); p.Heading(at, "缺少中文说明", ""); return; }
        p.Add("道具的中文名和说明来自创意工坊的 External Item Descriptions", workshop.Trouble != "" ? workshop.Trouble : "还没有订阅\n点「同意订阅」会用当前登录的 Steam 账号订阅\n以后可以随时取消", "");
        p.Choose(new[] { "同意订阅", "打开创意工坊页面", "以后再说" }, -1, delegate(int i) { if (i == 0) workshop.Subscribe(); else if (i == 1) Open(Workshop.Page); else workshop.Later = true; }).Stay = true;
        p.Heading(at, "缺少中文说明", "");
    }

    void Wiki(string name)
    {
        string q = Uri.EscapeDataString(name);
        Open(wiki == "bing" ? "https://www.bing.com/search?q=" + Uri.EscapeDataString("以撒的结合 " + name) : "https://isaac.huijiwiki.com/index.php?search=" + q);
    }
    string opened = "", quality = "", others = ""; readonly Dictionary<int, int> charges = new Dictionary<int, int>();
    // A click opens the details below the name. "place" tells apart the same item in two lists.
    Row Item(Page p, string place, string key, string other, bool explained, string right, string live, string picture, string below = "")
    {
        string note = !explained ? "" : live != "" ? live : texts.Short(key, Who);
        string name = texts.Name(key, other == "" || other == key ? Kind(key) + " " + key.Substring(1) : other), id = place + key; bool open = opened == id;
        Row r = p.Add(name, (below + "\n" + (open ? Details(key, true, live) : note)).Trim(), Join(right, Rank(key)));
        r.Icon = icons.Of(picture == "" ? key : picture);
        r.Indent = true;
        r.Click = delegate { opened = open ? "" : id; };
        ItemTexts.Extra x; string page = texts.Extras.TryGetValue(key, out x) ? x.Link : null;
        if (open)
        {
            Row b = p.Choose(page == "" ? new[] { "收起" } : new[] { page == null ? "打开网页" : "打开 mod 页面", "收起" }, -1, delegate(int i)
            {
                if (i == 0 && page != "")
                {
                    if (page == null) Wiki(name); else Open("https://steamcommunity.com/sharedfiles/filedetails/?id=" + page);
                }
                else opened = "";
            });
            b.Stay = true;
        }
        return r;
    }
    static string Kind(string key) { return key[0] == 'c' ? "道具" : key[0] == 't' ? "饰品" : key[0] == 'k' ? "卡牌" : "胶囊"; }
    int Who { get { return run != null && !modsOff ? Int("char") : -1; } }
    Dictionary<int, int> Had()
    {
        if (run == null || modsOff) return null;
        List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>();
        foreach (object o in List("items")) { Dictionary<string, object> d = (Dictionary<string, object>)o; l.Add(new KeyValuePair<string, int>("c" + d["id"], Convert.ToInt32(d["count"]))); }
        foreach (object o in List("trinkets")) l.Add(new KeyValuePair<string, int>("t" + ((Dictionary<string, object>)o)["id"], 1));
        foreach (object o in List("had")) l.Add(new KeyValuePair<string, int>("c" + o, 1));   // active items that were left behind count too
        Dictionary<int, int> r = texts.Count(l); foreach (object o in List("forms")) r[ItemTexts.Form(Convert.ToInt32(o))] = 3; return r;
    }
    // At the right of the name, after the price or the number of them.
    string Rank(string key)
    {
        if (key == "" || key[0] != 'c') return ""; int n = int.Parse(key.Substring(1)), charge;
        // What the running game says comes first, because other mods can change it.
        string rank = n > 0 && n <= quality.Length ? quality.Substring(n - 1, 1) : icons.Quality(n) >= 0 ? "" + icons.Quality(n) : "";
        if (quality == "") charge = icons.Charge(n); else charges.TryGetValue(n, out charge);
        return Join(rank != "" ? "品质 " + rank : "", charge > 0 ? "充能 " + charge : "");
    }
    string Details(string key, bool how, string live)
    {
        string s = texts.Details(key, Who, live, Had()), name = texts.Name(key, "");
        ItemTexts.Extra from; if (texts.Extras.TryGetValue(key, out from)) return (s + "\n" + (from.Mod == "" ? "来自创意工坊 mod，不是原版道具" : "来自 mod：" + from.Mod)).Trim();
        Achievement a = name == "" || !how ? null : achievements.All.Find(delegate(Achievement x) { return x.Prize == name; });
        if (a != null) s += "\n解锁方法：" + (a.Who < 0 ? "" : Achievements.Person(a.Who) + "，") + Need(a) + (unlocked == null ? "" : unlocked.Has(a.Id) ? "（已解锁）" : "（没解锁）");
        return s == "" ? "没有更多说明" : s.Trim();
    }

    // While folded only what lies in front of the player: seen on the screen, or else told by the game.
    public override void BuildSmall(Page p)
    {
        if (Screen && Confirmed.Count > 0) Recognised(p); else if (Live && !modsOff && run != null) Room(p);
    }
    // While the game tells what lies in the room, a picture that looks like something else is a mistake or follows the player.
    List<Seen> Confirmed
    {
        get
        {
            if (run == null || modsOff) return watch.Items; List<string> here = new List<string>();
            foreach (object o in List("room")) { Dictionary<string, object> d = (Dictionary<string, object>)o; here.Add((string)d["k"] + d["id"]); }
            return watch.Items.FindAll(delegate(Seen x) { return here.Contains(x.Key); });
        }
    }
    void Recognised(Page p) { foreach (Seen x in Confirmed) Item(p, "seen", x.Key, x.Key, true, "", "", ""); }
    void Room(Page p)
    {
        foreach (object o in List("room"))
        {
            Dictionary<string, object> d = (Dictionary<string, object>)o;
            object text, color; string key = (string)d["k"] + d["id"]; int price = Convert.ToInt32(d["price"]);
            string cost = price > 0 ? price + " 硬币" : price == -5 ? "要踩尖刺" : price == -6 ? "要用「" + texts.Name("t173", "你的灵魂") + "」换" : price < 0 && price > -10 ? "要用心换" : "";
            if ((bool)d["hidden"]) { if ((string)d["k"] == "c") p.Add("看不清的道具", "", cost).Indent = true; continue; }
            Item(p, "room", key, Convert.ToString(d["n"]), true, cost, d.TryGetValue("d", out text) && text != null ? texts.Live((string)text) : "",
                d.TryGetValue("c", out color) && color != null ? "q" + color : "");
        }
    }

    void Items(Page p)
    {
        Switches(p);
        int at = p.Rows.Count;
        if (Screen)
        {
            Recognised(p);
            if (icons.Busy) p.Add("正在从游戏里取道具图标，只有第一次要等十秒左右"); else if (!watch.Ready) p.Add("现在不能看屏幕认道具", "缺少图标资料，或读取画面时出错\n详情见 ModKitty 的日志");
            else if (Confirmed.Count == 0) p.Add("眼前没有认出道具", "进房间后等两秒\n浮窗不要挡住道具\n塔罗牌、普通卡牌、符文和胶囊认不出\n认不出时可在「工具」页输入名字" + (modsOff ? "\n关了 mod 读不到身上的道具" : ""));
            p.Heading(at, "看屏幕认到的", "从左到右");
            if (modsOff) return;
        }
        if (!Live && !modsOff) { p.Add("实时读取道具关着", "点上面的按钮打开后，会显示房间里和身上的道具。"); return; }
        if (modsOff)
        {
            p.Add("mod 已关，读不到身上和房间里的道具", "可打开「看屏幕认道具」，或在「工具」页输入名字\n「路线」不会自动打勾，「成就」照常\n在 MODS 菜单打开 ModKitty Overlay 即可恢复，联机时不能开", "");
            return;
        }
        if (run == null && !restart && silence.Why != "")
        {
            p.Add(silence.Why, silence.Help + (Screen ? "" : "\n点上面的「看屏幕认道具」，可以先看眼前的道具"));
            return;
        }
        if (run == null)
        {
            p.Add(restart ? "已经在游戏里放好了配套的小 mod，重启一次游戏就会生效" : "开始一局游戏，这里会显示身上和房间里的道具");
            return;
        }
        at = p.Rows.Count; Room(p);
        p.Heading(at, "这个房间", "");
        at = p.Rows.Count;
        object[] s = List("stats");
        if (s.Length == 6) p.Add(Join("伤害 " + s[0], "射速 " + s[1], "移速 " + s[2]), Join("射程 " + s[3], "弹速 " + s[4], "幸运 " + s[5], "天使房占比 " + run["angel"] + "%"));
        List<string> forms = new List<string>();
        foreach (object o in List("forms")) { int i = Convert.ToInt32(o); if (i < Forms.Length && !forms.Contains(Forms[i])) forms.Add(Forms[i]); }
        if (forms.Count > 0) p.Add("变身：" + string.Join("、", forms.ToArray()));
        p.Heading(at, "状态", "");
        at = p.Rows.Count;
        foreach (object o in List("cards")) Item(p, "", "k" + o, "卡牌 " + o, true, "", "", "");
        object[] pills = List("pills"), colors = List("colors");
        for (int i = 0; i < pills.Length; i++)
        {
            string color = i < colors.Length ? "q" + colors[i] : "";
            if (Convert.ToInt32(pills[i]) >= 0) Item(p, "", "p" + pills[i], "胶囊", true, "", "", color); else { Row r = p.Add("没吃过的胶囊"); r.Icon = icons.Of(color == "" ? "p" : color); r.Indent = true; }
        }
        foreach (object o in List("trinkets")) Owned(p, "t", (Dictionary<string, object>)o, true);
        p.Heading(at, "卡牌、胶囊和饰品", "");
        at = p.Rows.Count;
        object[] items = List("items");
        for (int i = items.Length - 1; i >= 0; i--) Owned(p, "c", (Dictionary<string, object>)items[i], Notes.All);   // the newest first
        p.Heading(at, "身上的道具", "" + items.Length);
    }
    void Owned(Page p, string kind, Dictionary<string, object> d, bool explained)
    {
        string key = kind + d["id"]; object n;
        Item(p, "", key, Convert.ToString(d["n"]), explained, d.TryGetValue("count", out n) && Convert.ToInt32(n) > 1 ? "×" + n : "", "", "");
    }

    void Find(Page p)
    {
        if (Search == "") { p.Add("输入道具、饰品、卡牌或胶囊的名字，中文或英文都可以，也可以搜说明里的字"); Folded(p); return; }
        int n = 0;
        foreach (bool byName in new[] { true, false })
            foreach (KeyValuePair<string, string[]> t in texts.All)
            {
                bool named = Found(t.Value[0]) || texts.IsEnglish(t.Key, Search); if (named != byName || !(named || Found(t.Value)) || ++n > 60) continue;
                Item(p, "find", t.Key, t.Key, true, "", "", "", Join(texts.English(t.Key), t.Key[0] == 'c' ? "道具 " + t.Key.Substring(1) : t.Key[0] == 't' ? "饰品" : t.Key[0] == 'k' ? "卡牌" : "胶囊"));
            }
        if (n == 0) p.Add("没有找到");
        if (n > 60) p.Add("还有 " + (n - 60) + " 个，请输入更多字");
    }

    // Routes

    class Step { public string Text, Note; public bool Done, Missed; }

    bool Has(int item) { foreach (object o in List("items")) if (Convert.ToInt32(((Dictionary<string, object>)o)["id"]) == item) return true; return false; }
    bool HasCard(int card) { foreach (object o in List("cards")) if (Convert.ToInt32(o) == card) return true; return false; }

    List<Step> Steps(string id)
    {
        List<Step> l = new List<Step>();
        bool on = run != null;
        int stage = on ? Int("stage") : 0, type = on ? Int("stageType") : 0, minutes = on ? Int("minutes") : 0;
        bool other = type >= 4, ascent = on && Bool("ascent"), home = stage == 13;
        bool greedMode = on && Int("difficulty") >= 2;
        bool pastMom = stage > 6, light = (stage == 10 || stage == 11) && type == 1, dark = (stage == 10 || stage == 11) && type == 0;
        if (id == "greed" || id == "greedier")
        {
            Add(l, "开局时选" + (id == "greed" ? "贪婪模式" : "更贪婪模式"), id == "greed" ? "更贪婪模式也算数" : "",
                greedMode && (id == "greed" || Int("difficulty") == 3), on && !(greedMode && (id == "greed" || Int("difficulty") == 3)));
            Add(l, "打败究极贪婪", id == "greedier" ? "第二形态也要打败" : "", false, false);
            return l;
        }
        if (greedMode) { Add(l, "贪婪模式里走不到", "", false, true); return l; }
        // After Dad's Note the way only leads back home.
        if (id != "beast" && id != "home" && (ascent || home || Has(Note))) { Add(l, "回溯和回家的路上走不到", "", false, true); return l; }
        if (id == "mother")
        {
            Add(l, "从第 1 章的头目房去下水道（或污水道）", "打败头目后，花 1 把钥匙打开旁边的门。要先解锁“秘密出口”", Has(Knife1) || (other && stage <= 2) || stage > 2, false);
            Add(l, "在下水道 II 拿到小刀碎片 1", "用白火变成灵魂，穿过镜子，在镜子里的宝箱房", Has(Knife1), !Has(Knife1) && stage > 2);
            Add(l, "在矿洞 II（或灰坑 II）拿到小刀碎片 2", "踩下 3 个黄按钮打开矿道，拿到后要一路跑出来。进矿洞要用 2 颗炸弹开门", Has(Knife2), !Has(Knife2) && stage > 4);
            Add(l, "在陵墓 II 打败妈妈的心，用小刀打开肉门", "进陵墓的门要扣 2 颗心", other && stage >= 7, pastMom && !(other && stage <= 8));
            Add(l, "在尸宫 II 打败母亲", "", false, false);
            return l;
        }
        if (id == "beast" || id == "home")
        {
            bool on2 = ascent || home || Has(Note);
            Add(l, "在第 3 章第 2 层打败妈妈，拿走全家福或底片", "", on2 || Has(Polaroid) || Has(Negative), pastMom && !on2);
            Add(l, "回到这一层的起始房间，用照片打开怪门", "要先解锁“奇怪的门”。不要进活板门", on2, pastMom && !on2);
            Add(l, "走到底，拿起爸爸的便条", "", on2, false);
            Add(l, "一路往回走到地下室", "", home, false);
            if (id == "beast") { Add(l, "回到家，睡妈妈的床，打败祸兽", "", false, false); return l; }
            Add(l, "带着红钥匙、裂开的钥匙或该隐的魂石到家", "回溯时可以留意宝箱房和商店里的裂开的钥匙", on && (Has(RedKey) || HasCard(CrackedKey)), false);
            Add(l, "在家里走廊左边用钥匙打开暗门", "用普通角色进去，就会解锁对应的堕化角色", false, false);
            return l;
        }
        Add(l, "打败妈妈（第 3 章第 2 层）", id == "rush" ? "要在 20 分钟内" : id == "blue" ? "打完拿全家福" : id == "lamb" ? "打完拿底片" : "", pastMom, id == "rush" && on && !pastMom && minutes >= 20 && !Bool("bossRush"));
        if (id == "rush") { Add(l, "进头目房里新开的门，打完全部头目", "", on && Bool("bossRush"), pastMom && !Bool("bossRush")); return l; }
        if (id == "blue") Add(l, "身上有全家福", "", Has(Polaroid), pastMom && !Has(Polaroid));
        if (id == "lamb") Add(l, "身上有底片", "", Has(Negative), pastMom && !Has(Negative));
        if (id == "mega") Add(l, "集齐两块天使钥匙", "炸开天使房的雕像，或在献祭房里打败天使。爸爸的钥匙也能开门", Has(DadsKey) || (Has(Key1) && Has(Key2)), false);
        bool pastHeart = stage > 8;
        Add(l, "打败妈妈的心（第 4 章第 2 层）", id == "hush" ? "要在 30 分钟内" : "", pastHeart, id == "hush" && on && !pastHeart && minutes >= 30);
        if (id == "heart") return l;
        if (id == "hush") { Add(l, "进头目房里新开的门，打败死寂", "", on && Bool("hush"), stage > 9 && !Bool("hush")); return l; }
        if (id == "isaac" || id == "blue") Add(l, "走光柱去教堂，打败以撒", "", stage == 11 && type == 1, dark || stage > 11);
        if (id == "satan" || id == "lamb") Add(l, "走活板门去阴间，打败撒旦", "", stage == 11 && type == 0, light || stage > 11);
        if (id == "blue") Add(l, "在宝箱层打败 ???", "", false, stage > 11);
        if (id == "lamb") Add(l, "在暗室打败羔羊", "", false, stage > 11);
        if (id == "mega") Add(l, "到宝箱层或暗室，打开起始房间上方的金门", "要带着全家福或底片，才能下到这一层", false, stage > 11);
        if (id == "void")
        {
            Add(l, "进入虚空的传送门", "打败死寂后一定会开；打败其他最终头目后也有机会开", stage == 12, false);
            Add(l, "在虚空的头目房里找到并打败精神错乱", "", false, false);
        }
        return l;
    }
    static void Add(List<Step> l, string text, string note, bool done, bool missed) { Step s = new Step(); s.Text = text; s.Note = note; s.Done = done; s.Missed = missed && !done; l.Add(s); }

    // The achievement for this character and goal. Tainted characters get one for several goals together.
    Achievement Prize(int who, string id)
    {
        if (who >= 17)
        {
            if (id == "isaac" || id == "blue" || id == "satan" || id == "lamb") id = "four";
            else if (id == "rush" || id == "hush") id = "two";
            else if (id == "heart" || id == "greed" || id == "home") return null;
        }
        return achievements.Of(id == "home" ? who + 17 : who, id);
    }

    void Routes(Page p)
    {
        List<string> names = new List<string>(); names.Add("总览");
        foreach (Goal g in Goals) names.Add(g.Name);
        p.Choose(names.ToArray(), goal, delegate(int i) { goal = i; });
        int who = run != null ? Achievements.FromGame(Int("char")) : person;
        if (who < 0) who = 0;
        int at = p.Rows.Count;
        if (goal > 0)
        {
            Goal g = Goals[goal - 1];
            Achievement a = Prize(who, g.Id);
            bool next = false;
            foreach (Step s in Steps(g.Id))
            {
                Row r = p.Tick(s.Text, s.Missed ? Join("这一局已经错过", s.Note) : s.Note, s.Done); r.Late = s.Missed;
                if (!s.Done && !s.Missed && !next) { next = true; if (run != null) r.Right = "下一步"; }
            }
            p.Heading(at, g.Name, "");
            at = p.Rows.Count;
            if (a != null)
            {
                bool have = unlocked != null && unlocked.Has(a.Id);
                p.Tick(a.Prize, Need(a), have).Right = Rank(a.Key);
                p.Heading(at, Achievements.Person(who) + "的奖励", have ? "已解锁" : "");
            }
            return;
        }
        foreach (bool open in new[] { true, false })
        {
            at = p.Rows.Count;
            for (int i = 0; i < Goals.Length; i++)
            {
                List<Step> steps = Steps(Goals[i].Id);
                Step missed = steps.Find(delegate(Step s) { return s.Missed; }), next = steps.Find(delegate(Step s) { return !s.Done; });
                if ((missed == null) != open) continue;
                Achievement a = Prize(who, Goals[i].Id);
                int n = i;
                Row r = p.Add(Goals[i].Name, open ? (next == null ? "已经完成" : "下一步：" + next.Text) : "");
                r.Right = a == null || unlocked == null ? "" : unlocked.Has(a.Id) ? "已解锁" : "没解锁";
                r.Click = delegate { goal = n + 1; };
            }
            p.Heading(at, run == null ? "全部路线" : open ? "这一局还能走" : "这一局走不到", Achievements.Person(who));
        }
    }

    // Achievements

    static string Need(Achievement a)
    {
        if (a.Who < 0) return a.What;
        string what;
        switch (a.What)
        {
            case "all": what = "困难模式拿齐全部标记"; break;
            case "four": what = "打败以撒、???、撒旦和羔羊"; break;
            case "two": what = "完成 Boss Rush 并打败死寂"; break;
            case "heart": what = "困难模式打败妈妈的心"; break;
            case "home": what = "用" + Achievements.Person(a.Who - 17) + "在家打开暗门"; break;
            case "greed": what = "打败究极贪婪"; break;
            case "greedier": what = "在更贪婪模式打败究极贪婪"; break;
            case "rush": what = "完成 Boss Rush"; break;
            default: what = "打败" + Array.Find(Goals, delegate(Goal g) { return g.Id == a.What; }).Name; break;
        }
        return what;
    }

    void Unlocks(Page p)
    {
        if (unlocked == null) { p.Add("没有找到忏悔+ 的存档"); return; }
        p.Choose(new[] { "普通角色", "堕化角色", "其他" }, group, delegate(int i)
        {
            group = i; follow = false;
            if (i == 0) person %= 17; else if (i == 1 && person < 17) person += 17;
        });
        int at, done = 0, all = 0;
        if (group < 2)
        {
            if ((person >= 17) != (group == 1)) person = group == 1 ? person % 17 + 17 : person % 17;
            p.Choose(Achievements.People, person % 17, delegate(int i) { person = group * 17 + i; follow = false; });
        }
        at = p.Rows.Count;
        foreach (Achievement a in achievements.All)
        {
            if (group < 2 ? a.Who != person : a.Who >= 0) continue;
            bool have = unlocked.Has(a.Id); all++; if (have) done++;
            if (have && !Notes.All) continue;
            string prize = a.Prize, id = "prize" + a.Id; bool open = opened == id;
            string note = Join(prize, Rank(a.Key)); if (open) foreach (KeyValuePair<string, string[]> t in texts.All) if (t.Value[0] == prize) { note += "\n" + Details(t.Key, false, ""); break; }
            Row r = p.Tick(Need(a), note, have); r.Click = delegate { opened = open ? "" : id; };
            if (open) p.Choose(new[] { "打开网页", "收起" }, -1, delegate(int i) { if (i == 0) Wiki(prize); else opened = ""; }).Stay = true;
        }
        if (done == all) p.Add("全部解锁了");
        p.Heading(at, group < 2 ? Achievements.Person(person) : "其他成就", done + "/" + all);
    }
}
