// The console page: common commands by click. The small mod in the game reads them from a Lua file and runs them there.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

class Commands
{
    static readonly string[] Parts = { "常用", "掉落", "地形", "传送", "角色", "全部指令" };
    // A heading, then name=command. The commands and their numbers are the ones in the game's own program and manual (tools\LuaDocs).
    static readonly string[][] Common = {
        new[] { "作弊开关，再点一次关闭", "无敌=debug 3", "攻击力 +40=debug 4", "主动道具无限充能=debug 8", "超高幸运=debug 9", "敌人很快死光=debug 10" },
        new[] { "房间", "回到上一个房间=rewind", "商店补货=restock", "随机道具=spawn 5.100", "换一张本层地图=reseed" },
        new[] { "从道具池随机给一个道具", "宝箱房=combo 0.1", "商店=combo 1.1", "头目=combo 2.1", "恶魔房=combo 3.1", "天使房=combo 4.1", "隐藏房=combo 5.1", "图书馆=combo 6.1",
            "挑战房=combo 7.1", "金箱=combo 8.1", "红箱=combo 9.1", "乞丐=combo 10.1", "恶魔乞丐=combo 11.1", "诅咒房=combo 12.1", "钥匙乞丐=combo 13.1" },
        new[] { "本层的诅咒", "没有诅咒=curse 0", "黑暗=curse 1", "迷宫=curse 2", "迷途=curse 4", "未知=curse 8", "诅咒=curse 16", "混乱=curse 32", "致盲=curse 64", "大房间=curse 128" },
        new[] { "显示信息，再点一次关闭", "伤害数字=debug 7", "敌人血量=debug 15", "碰撞范围=debug 6", "房间信息=debug 5", "道具信息=debug 12", "实体坐标=debug 1", "格子=debug 2", "格子信息=debug 11", "格子碰撞点=debug 13", "Lua 内存=debug 14" } };
    static readonly string[][] Drops = {
        new[] { "心", "红心=5.10.1", "半红心=5.10.2", "双红心=5.10.5", "魂心=5.10.3", "半魂心=5.10.8", "黑心=5.10.6", "混合心=5.10.10", "永恒之心=5.10.4", "金心=5.10.7", "骨心=5.10.11", "腐心=5.10.12" },
        new[] { "硬币", "1 分硬币=5.20.1", "5 分硬币=5.20.2", "10 分硬币=5.20.3", "双硬币=5.20.4", "幸运币=5.20.5", "金硬币=5.20.7" },
        new[] { "炸弹", "炸弹=5.40.1", "双炸弹=5.40.2", "金炸弹=5.40.4", "超大炸弹=5.40.7" },
        new[] { "钥匙和电池", "钥匙=5.30.1", "双钥匙=5.30.3", "充能钥匙=5.30.4", "金钥匙=5.30.2", "小电池=5.90.2", "电池=5.90.1", "超级电池=5.90.3", "金电池=5.90.4" },
        new[] { "卡牌、胶囊和饰品", "随机卡牌=5.300", "随机胶囊=5.70", "随机饰品=5.350", "福袋=5.69.1", "黑福袋=5.69.2" },
        new[] { "箱子", "普通箱=5.50", "金箱=5.60", "红箱=5.360", "石箱=5.51", "尖刺箱=5.52", "永恒箱=5.53", "拟态箱=5.54", "旧箱子=5.55", "木箱=5.56", "超级箱=5.57", "闹鬼箱=5.58" },
        new[] { "机器", "赌博机=6.1", "献血机=6.2", "预言机=6.3", "补货机=6.10", "娃娃机=6.16", "忏悔机=6.17" },
        new[] { "乞丐", "乞丐=6.4", "恶魔乞丐=6.5", "赌球乞丐=6.6", "钥匙乞丐=6.7", "炸弹乞丐=6.9", "电池乞丐=6.13", "腐烂乞丐=6.18" } };
    static readonly string[][] Ground = {
        new[] { "石头", "石头=1000", "炸弹石=1001", "特殊石头=1002", "标记石头=1003", "超级标记石头=1004", "方块=1900" },
        new[] { "机关", "活板门=9000", "楼梯=9100", "压力板=4500", "奖励压力板=4500.1", "锁=4000", "TNT 炸药桶=1300", "尖刺=1930", "伸缩尖刺=1931", "坑=3000", "蜘蛛网=1940", "重力区=10000" },
        new[] { "火堆和雕像", "火堆=1400", "恶魔雕像=5000", "天使雕像=5001" },
        new[] { "大便", "普通=1500", "玉米=1495", "红色=1490", "金色=1496", "彩虹=1494", "黑色=1497", "白色=1498" } };
    static readonly string[][] Travel = {
        new[] { "第 1 章", "地下室 1=stage 1", "地下室 2=stage 2", "地窖 1=stage 1a", "地窖 2=stage 2a", "燃烧地下室 1=stage 1b", "燃烧地下室 2=stage 2b", "下水道 1=stage 1c",
            "下水道 2=stage 2c", "污水井 1=stage 1d", "污水井 2=stage 2d" },
        new[] { "第 2 章", "洞穴 1=stage 3", "洞穴 2=stage 4", "墓穴 1=stage 3a", "墓穴 2=stage 4a", "淹水洞穴 1=stage 3b", "淹水洞穴 2=stage 4b", "矿洞 1=stage 3c", "矿洞 2=stage 4c", "灰坑 1=stage 3d", "灰坑 2=stage 4d" },
        new[] { "第 3 章", "深牢 1=stage 5", "深牢 2=stage 6", "坟场 1=stage 5a", "坟场 2=stage 6a", "阴湿深牢 1=stage 5b", "阴湿深牢 2=stage 6b", "陵墓 1=stage 5c", "陵墓 2=stage 6c", "炼狱 1=stage 5d", "炼狱 2=stage 6d" },
        new[] { "第 4 章", "子宫 1=stage 7", "子宫 2=stage 8", "血宫 1=stage 7a", "血宫 2=stage 8a", "结痂子宫 1=stage 7b", "结痂子宫 2=stage 8b", "尸宫 1=stage 7c", "尸宫 2=stage 8c" },
        new[] { "最后几层", "死寂=stage 9", "教堂=stage 10a", "宝箱层=stage 11a", "阴间=stage 10", "暗室=stage 11", "虚空=stage 12", "家=stage 13" },
        new[] { "特殊房间", "商店=goto s.shop.1", "宝箱房=goto s.treasure.1", "天使房=goto s.angel.1", "恶魔房=goto s.devil.1", "隐藏房=goto s.secret.1",
            "超级隐藏房=goto s.supersecret.1", "究极隐藏房=goto s.ultrasecret.1", "星象房=goto s.planetarium.1", "图书馆=goto s.library.1", "献祭房=goto s.sacrifice.1",
            "诅咒房=goto s.curse.1", "挑战房=goto s.challenge.1", "赌博房=goto s.arcade.1", "骰子房=goto s.dice.1", "金箱房=goto s.chest.1", "卧室=goto s.isaacs.1",
                "脏卧室=goto s.barren.1", "黑市=goto s.blackmarket.1", "错误房=goto s.error.1" } };

    readonly string folder;   // the saved data of the small mod that reads the commands
    readonly List<string> sent = new List<string>();   // the latest ones
    long number; string waiting = ""; DateTime since;
    string failed = "";   // the latest one, when it could not be written to all files
    int part, asked = -1;
    // From the game: the number of the last command that ran, and its answer.
    long ran; string answer = "", trouble = "";

    public Commands(string folder, int part) { this.folder = folder; this.part = part; }

    public void Hear(long number, string answer, string trouble)
    {
        ran = number;
        this.answer = answer;
        if (trouble != this.trouble && trouble != "") Host.Log("the game could not read the commands: " + trouble);
        this.trouble = trouble;
    }

    public void Send(string command)
    {
        command = command.Replace("\r", "").Replace("\n", "").Trim(); if (command == "") return;
        // The game may have read a failed one from the first file. The same command again keeps its number, so that it runs only once.
        if (command != failed)
        {
            if (failed != "") sent.RemoveAt(sent.Count - 1);
            number = Math.Max(number + 1, (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds);
            sent.Add("[" + number + ", \"" + command.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"]");
            if (sent.Count > 10) sent.RemoveAt(0);
        }
        failed = "";
        waiting = command; since = DateTime.UtcNow;
        // One file for each of the three saves of the game. The game may be reading at this moment.
        for (int i = 0; ; i++)
            try
            {
                Directory.CreateDirectory(folder);
                for (int slot = 1; slot <= 3; slot++)
                    File.WriteAllText(Path.Combine(folder, "save" + slot + ".dat"), "[" + string.Join(", ", sent.ToArray()) + "]",
                        new UTF8Encoding(false));
                break;
            }
            catch (IOException)
            {
                if (i == 5)
                {
                    failed = command;
                    waiting = "";
                    answer = "指令没有写进去，请再点一次";
                    ran = 0;
                    return;
                }
                System.Threading.Thread.Sleep(20);
            }
    }

    // True: the page should be drawn again because the game did not answer.
    bool late;
    public bool Look() { bool now = waiting != "" && ran < number && DateTime.UtcNow > since.AddSeconds(3); bool changed = now != late; late = now; return changed; }

    string Status()
    {
        if (waiting == "") return answer != "" && ran == 0 ? answer : "";
        if (ran < number) return late ? "「" + waiting + "」还没执行。" + (trouble != "" ? "游戏没有读到指令，请看 ModKitty 的日志" : "请回到游戏里看看，或者重启一次游戏再试") : "正在执行「" + waiting + "」";
        string a = answer.Trim(); if (a.Length > 200) a = a.Substring(0, 200);
        if (a.StartsWith("Enabled")) a = "已打开"; else if (a.StartsWith("Disabled")) a = "已关闭";
        return "「" + waiting + "」" + (a == "" ? "已执行" : a);
    }

    // "ready": the game runs the new small mod and a run is going on; else the reason why nothing can be clicked.
    public void Build(Page p, string problem, string search, ItemTexts texts, Func<string, string> rank)
    {
        bool ready = problem == "";
        if (!ready) p.Add(problem); else { string s = Status(); if (s != "") p.Add(s); }
        if (search != "") { Typed(p, search, ready, texts, rank); return; }
        p.Choose(Parts, part, delegate(int i) { part = i; asked = -1; });
        if (part == 0) Groups(p, Common, "", ready);
        else if (part == 1) Groups(p, Drops, "spawn ", ready);
        else if (part == 2) Groups(p, Ground, "gridspawn ", ready);
        else if (part == 3) Groups(p, Travel, "", ready);
        else if (part == 4) People(p, ready);
        else Help(p);
    }

    void Groups(Page p, string[][] groups, string before, bool ready)
    {
        foreach (string[] g in groups)
        {
            int at = p.Rows.Count; string[] all = g; string[] names = new string[g.Length - 1]; for (int i = 0; i < names.Length; i++) names[i] = g[i + 1].Substring(0, g[i + 1].IndexOf('='));
            p.Choose(names, -1, delegate(int i) { if (ready) Send(before + all[i + 1].Substring(all[i + 1].IndexOf('=') + 1)); }).Stay = true;
            p.Heading(at, g[0], "");
        }
    }

    // Both lose the run that is going on, so they ask first. "asked": a character, or 100 and the number of a challenge.
    void People(Page p, bool ready)
    {
        int at = p.Rows.Count; string[] names = new string[34]; for (int i = 0; i < 34; i++) names[i] = Achievements.Person(i);
        if (asked >= 0)
        {
            int type = 0; while (asked < 100 && Achievements.FromGame(type) != asked) type++;
            p.Add("现在这一局会丢失。确定要" + (asked < 100 ? "用" + names[asked] + "重新开始" : "开始挑战 " + (asked - 100)) + "吗？"); string start = asked < 100 ? "restart " + type : "challenge " + (asked - 100);
            p.Choose(new[] { "确定", "取消" }, -1, delegate(int i) { asked = -1; if (i == 0 && ready) Send(start); });
            return;
        }
        p.Choose(names, asked, delegate(int i) { asked = i; });
        p.Heading(at, "换角色重新开始", ""); at = p.Rows.Count;
        string[] numbers = new string[45]; for (int i = 0; i < 45; i++) numbers[i] = "" + (i + 1);
        p.Choose(numbers, asked - 101, delegate(int i) { asked = 101 + i; });
        p.Heading(at, "进入挑战", "");
    }

    void Typed(Page p, string search, bool ready, ItemTexts texts, Func<string, string> rank)
    {
        Row run = p.Add("执行这条指令", search); if (ready) run.Click = delegate { Send(search); };
        int n = 0, at = p.Rows.Count;
        foreach (KeyValuePair<string, string[]> t in texts.All)
        {
            string key = t.Key, id = key.Substring(1);
            if (t.Value[0].IndexOf(search, StringComparison.CurrentCultureIgnoreCase) < 0 && !texts.IsEnglish(t.Key, search) && key != search && id != search) continue;
            if (++n > 20) break;
            string give = "g " + key, place = key[0] == 'c' ? "spawn 5.100." + id : key[0] == 't' ? "spawn 5.350." + id : key[0] == 'k'
                ? "spawn 5.300." + id : null, take = key[0] == 'c' || key[0] == 't' ? "r " + key : null;
            p.Add(t.Value[0], "", (key[0] == 'c' ? "道具 " : key[0] == 't' ? "饰品 " : key[0] == 'k' ? "卡牌 " : "胶囊 ") + id + (rank(key) == "" ? "" : " · " + rank(key)));
            List<string> names = new List<string>(), what = new List<string>(); names.Add("给我"); what.Add(give);
            if (place != null) { names.Add("放在房间里"); what.Add(place); } if (take != null) { names.Add("拿走"); what.Add(take); }
            p.Choose(names.ToArray(), -1, delegate(int i) { if (ready) Send(what[i]); }).Stay = true;
        }
        if (n > 0) p.Heading(at, "道具", n > 20 ? "只列出前 20 个" : "");
    }

    // Every command the game knows, apart from those that only help its makers.
    static readonly string[][] All = {
        new[] { "道具", "giveitem（g）c编号=给道具。t 是饰品，k 是卡牌，p 是胶囊，也可以写英文名", "g T编号=给金色饰品", "remove（r）c编号=拿走道具或饰品，r * 拿走全部",
            "giveitem2、remove2（g2、r2）=对以扫给或拿走", "combo 道具池.数量=从道具池随机给几个道具", "listcollectibles=列出身上的道具", "costumetest 数量=随机换几件外观" },
        new[] { "房间里", "spawn 类型.种类.编号=放任何东西，敌人也行，例如 spawn 5.100.1 是道具 1", "gridspawn 编号=在随机位置放石头、机关等", "restock=商店补货", "rewind=回到上一个房间，刚死时也能用", "delirious 编号=叫出精神错乱形态的头目" },
        new[] { "楼层和房间", "stage 编号=去某一层，后面加 a、b、c、d 是同一章的其他楼层。不存在的楼层会让游戏崩溃", "goto s.房间.编号=去特殊房间，例如 goto s.shop.1", "goto d.编号=去普通房间", "reseed=这一层换一张地图", "curse 编号=设定诅咒，把几个编号加起来就能同时有" },
        new[] { "一局", "restart 编号=重新开始，写编号就换成那个角色", "addplayer 编号=加一个角色，由同一个玩家一起控制", "challenge 编号=进入挑战。没有的编号会让游戏崩溃", "seed 种子=用这个种子重新开始，要大写",
            "eggs=解锁全部彩蛋种子", "clearseeds=去掉这一局的彩蛋效果", "cutscene 编号=播放过场动画", "time=显示这一局的时间" },
        new[] { "辅助", "debug 编号=作弊和显示信息的开关", "macro 名字=连着执行游戏里准备好的一组指令", "repeat 次数=重复上一条，太多次会卡住", "copy 数量=复制最近几条指令", "clear=清空控制台的文字", "playsfx 编号=播放音效" },
        new[] { "给做 mod 的人", "lua 代码（l）=执行一行 Lua", "luarun 文件=执行一个 Lua 文件", "luamod 文件夹=重新载入一个 mod", "luamem=显示 Lua 用了多少内存", "clearcache、reloadfx、reloadshaders、reloadwisps=重新载入资源" } };

    static void Help(Page p)
    {
        int at = p.Rows.Count;
        p.Add("在上面的搜索框里输入", "完整的指令：点「执行」，不用打开控制台\n道具名或编号：可以拿到、放在房间里或拿走");
        p.Add("成就", "新存档要先在不开控制台和 mod 的情况下打败一次妈妈，之后才能解锁成就。");
        p.Heading(at, "怎么用", "");
        foreach (string[] g in All)
        {
            at = p.Rows.Count; for (int i = 1; i < g.Length; i++) { int cut = g[i].IndexOf('='); p.Add(g[i].Substring(0, cut), g[i].Substring(cut + 1)); }
            p.Heading(at, g[0], "");
        }
    }
}
