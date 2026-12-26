// The Chinese descriptions come from the workshop mod "External Item Descriptions". This finds it, or subscribes to it when the player agrees.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

class Workshop
{
    public const string App = "250900", Item = "836319872", Page = "https://steamcommunity.com/sharedfiles/filedetails/?id=" + Item;
    readonly string game, program; Task<string> work;
    public string Trouble = ""; public bool Later;
    public bool Busy { get { return work != null; } }
    public Workshop(string game, string program) { this.game = game; this.program = program; }

    // The game copies what Steam has downloaded into its "mods" folder at its next start. Until then the download itself is read.
    public static string Folder(string game)
    {
        string mods = Path.Combine(game, "mods");
        foreach (string f in Directory.Exists(mods) ? Directory.GetDirectories(mods, "external item descriptions*") : new string[0])
            if (Complete(f)) return f;
        string steam = Path.GetFullPath(Path.Combine(game, @"..\..\workshop\content", App, Item)); return Complete(steam) ? steam : "";
    }
    static bool Complete(string f) { return File.Exists(Path.Combine(f, @"descriptions\ab+\zh_cn.lua")); }

    public void Subscribe()
    {
        if (work != null) return; Trouble = "";
        work = Task.Run(delegate
        {
            ProcessStartInfo s = new ProcessStartInfo(program, "\"" + game + "\" " + App + " " + Item); s.UseShellExecute = false; s.CreateNoWindow = true; s.RedirectStandardOutput = true;
            using (Process p = Process.Start(s)) { string l = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return l; }
        });
    }
    // True once, when it is done.
    public bool Look()
    {
        if (work == null || !work.IsCompleted) return false;
        string s = work.IsFaulted ? "failed: " + work.Exception.GetBaseException().Message : work.Result; work = null; Host.Log("workshop: " + s);
        if (Folder(game) == "") Trouble = s == "subscribed" || s == "installed" ? "已经订阅，Steam 还在下载\n下载完后自动显示中文说明" : "没能自动订阅\n可打开创意工坊页面，在那里点「订阅」";
        return true;
    }
}
