// Finds out why the small mod in the game gives no data during a run. The game's own log names the mods it runs and each run that starts.
using System;
using System.IO;
using System.Text.RegularExpressions;

class Silence
{
    const string Script = "mods/modkitty-overlay/main.lua";
    readonly Places places;
    readonly string game, log;
    readonly DateTime started;
    DateTime next, read;
    bool heard, late;
    string error = "", told = "";
    public string Why = "", Help = "";

    // "log": the log of the game, "" for none.
    public Silence(Places places, string game, string log, DateTime started)
    {
        this.places = places;
        this.game = game;
        this.log = log;
        this.started = started;
    }

    // The small mod wrote something: its own error, or "".
    public void Heard(string problem)
    {
        heard = true;
        error = problem;
        next = read = DateTime.MinValue;
    }

    // True when the answer changed.
    public bool Look()
    {
        if (DateTime.UtcNow < next) return false;
        next = DateTime.UtcNow.AddSeconds(3);
        string before = Why;
        if (error != "") Set("游戏里的小 mod 出错了", "请把 ModKitty 的日志发给作者", "the small mod reports: " + error);
        else if (heard) Set("", "", "");
        else ReadLog();
        // Also when no run was noticed: that can be the mistake.
        if (!heard && !late && DateTime.UtcNow - started > TimeSpan.FromMinutes(2) && log != "")
        {
            late = true;
            Trace.Write("no data two minutes after the start of the game" + (File.Exists(log) ? Facts(Host.ReadText(log).Replace('\\', '/')) : "; no log of the game"));
        }
        return Why != before;
    }

    void ReadLog()
    {
        if (log == "" || !File.Exists(log)) return;
        DateTime time = File.GetLastWriteTimeUtc(log);
        if (time < started || time == read) return;
        string text = Host.ReadText(log).Replace('\\', '/');
        read = time;

        // Mods are loaded again after they are turned on or off.
        int load = text.LastIndexOf("begin list mods", StringComparison.Ordinal);
        int run = text.LastIndexOf("RNG Start Seed", StringComparison.Ordinal);
        if (run < 0 || run < load) { Set("", "", ""); return; }
        string mods = text.Substring(Math.Max(0, load));
        // It writes twice a second, so give it a moment.
        if (DateTime.UtcNow - started < TimeSpan.FromSeconds(5)) { read = DateTime.MinValue; return; }
        if (mods.IndexOf(Script, StringComparison.OrdinalIgnoreCase) < 0)
            Set("游戏没有加载 ModKitty Overlay", "在游戏的 MODS 菜单里打开它，退出游戏再打开\n还是不行，请把 ModKitty 的日志发给作者", "the game did not load the small mod" + Facts(text));
        else
            Set("小 mod 已经加载，但没有写出数据", "退出游戏再打开试一次\n还是不行，请把 ModKitty 的日志发给作者", "the small mod is loaded but writes nothing" + Facts(text));
    }

    void Set(string why, string help, string detail)
    {
        Why = why;
        Help = help;
        if (detail == "" || detail == told) return;
        told = detail;
        Trace.Write(detail);
    }

    // What is needed to find the cause on another computer.
    string Facts(string text)
    {
        string data = places.Data(GameMod.Name), facts = "; reads " + data;
        if (!Directory.Exists(data)) facts += " (no such folder)";
        else foreach (string f in Directory.GetFiles(data)) facts += "; " + Path.GetFileName(f) + " " + File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm:ss");
        facts += "; main.lua " + (File.Exists(Path.Combine(places.Root, Script)) ? "is there" : "is missing");
        string paths = Path.Combine(game, "savedatapath.txt");
        if (File.Exists(paths)) facts += "; " + Regex.Match(Host.ReadText(paths), @"Modding Data Path:[^\r\n]*").Value;
        facts += "; mods loaded " + Regex.Matches(text, "begin list mods").Count + " times, the small mod run " + Regex.Matches(text, Regex.Escape(Script), RegexOptions.IgnoreCase).Count
            + " times, runs started " + Regex.Matches(text, "RNG Start Seed").Count;
        int lines = 0;
        foreach (Match m in Regex.Matches(text, @"[^\r\n]*(modkitty|not a writable|for writing)[^\r\n]*", RegexOptions.IgnoreCase))
        {
            if (Regex.IsMatch(m.Value, "LOADED MOD|Running Lua Script")) continue;
            if (++lines > 10) break;
            facts += "; game: " + m.Value.Trim();
        }
        return facts;
    }
}
