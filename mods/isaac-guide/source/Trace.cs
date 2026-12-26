// Notes for finding a problem on another computer: what is there at the start, then only what changes. The name of the Windows user is left out.
using System;
using System.IO;
using System.Text.RegularExpressions;

static class Trace
{
    const int Most = 150;   // lines for each start
    public static bool On;
    static int lines;
    static readonly object one = new object();

    public static void Write(string text)
    {
        if (!On) return;
        lock (one)
        {
            if (++lines > Most) return;
            Host.Log(Mask(text));
        }
    }

    public static string Mask(string text)
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (user == "") return text;
        string any = Regex.Escape(user).Replace(@"\\", @"[\\/]+");
        return Regex.Replace(text, any, "%USERPROFILE%", RegexOptions.IgnoreCase);
    }

    public static void Start(string here, string game, Places places, string settings, string modFolder, string saves, string texts)
    {
        // Nothing here may keep the guide from opening.
        try
        {
            Write("version " + Value(Path.Combine(here, "mod.json"), "\"version\": *\"([^\"]+)") + "; " + Environment.OSVersion.VersionString);
            Write("game " + Describe(Path.Combine(game, "isaac-ng.exe")));
            Write("savedatapath.txt: " + Value(Path.Combine(game, "savedatapath.txt"), "(Save Data Path:[^\r\n]*)") + "; " + Value(Path.Combine(game, "savedatapath.txt"), "(Modding Data Path:[^\r\n]*)"));
            Write("settings " + Describe(settings) + "; EnableMods=" + Value(settings, "EnableMods=(\\d+)") + "; SteamCloud=" + Value(settings, "SteamCloud=(\\d+)")
                + "; window " + Value(settings, "WindowWidth=(\\d+)") + " x " + Value(settings, "WindowHeight=(\\d+)") + "; Fullscreen=" + Value(settings, "Fullscreen=(\\d+)"));
            Write("game log " + Describe(Path.Combine(places.Save, "log.txt")));
            foreach (string name in new[] { GameMod.Name, GameMod.Reader })
            {
                string folder = Path.Combine(Path.GetDirectoryName(modFolder), name), own = Path.Combine(here, "game-mod", name, "main.lua"), there = Path.Combine(folder, "main.lua");
                bool same = File.Exists(there) && File.Exists(own) && File.ReadAllText(there) == File.ReadAllText(own);
                Write("small mod " + Describe(there) + "; " + (same ? "current" : "different") + "; " + (File.Exists(Path.Combine(folder, "disable.it")) ? "turned off" : "not turned off"));
            }
            foreach (string root in new[] { places.Root, game, places.Save }) Write("data " + List(Path.Combine(root, "data", GameMod.Name), "*"));
            Write("Steam " + (Unlocked.Steam() ?? "not found") + "; saves " + (saves == null ? "not found" : List(saves, "*persistentgamedata*.dat")));
            Write("descriptions " + (texts == null ? "not found" : texts));
        }
        catch (Exception e)
        {
            if (!Host.IsReadError(e)) throw;
            Write("the notes are not complete: " + e.Message);
        }
    }

    static string Value(string file, string pattern)
    {
        if (!File.Exists(file)) return "(no file)";
        Match m = Regex.Match(Host.ReadText(file), pattern);
        return m.Success ? m.Groups[1].Value.Trim() : "(not there)";
    }

    static string Describe(string file)
    {
        if (!File.Exists(file)) return file + " (missing)";
        return file + " (" + new FileInfo(file).Length + " bytes, " + File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm:ss") + ")";
    }

    public static string List(string folder, string pattern)
    {
        if (!Directory.Exists(folder)) return folder + " (no such folder)";
        string text = folder + ":";
        foreach (string f in Directory.GetFiles(folder, pattern))
            text += " " + Path.GetFileName(f) + " (" + new FileInfo(f).Length + " bytes, " + File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm:ss") + ")";
        return text;
    }
}
