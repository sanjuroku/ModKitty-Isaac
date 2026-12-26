// Where the game keeps its settings, saves, mods and what mods save. It takes other folders when it cannot write to the usual ones,
// and names them in savedatapath.txt; without that file every place it knows is tried.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

class Places
{
    const string Own = @"My Games\Binding of Isaac Repentance+";
    readonly string game;
    public readonly string Save;   // settings, log and the saves that are not in the Steam Cloud
    public readonly string Root;   // holds "mods" and "data"

    public Places(string game)
    {
        this.game = game;
        string file = Path.Combine(game, "savedatapath.txt");
        List<string> saves = new List<string>();
        saves.Add(Named(file, "Save Data Path"));
        // The game goes by the user's folder, also when Windows has moved the documents to another place.
        saves.Add(Host.Folder(Environment.SpecialFolder.UserProfile, @"Documents\" + Own));
        saves.Add(Host.Folder(Environment.SpecialFolder.MyDocuments, Own));
        Save = saves[2];
        DateTime newest = DateTime.MinValue;
        foreach (string folder in saves)
        {
            if (folder == "") continue;
            string log = Path.Combine(folder, "log.txt");
            if (!File.Exists(log) || File.GetLastWriteTimeUtc(log) <= newest) continue;
            newest = File.GetLastWriteTimeUtc(log);
            Save = folder;
        }
        string mods = Named(file, "Modding Data Path");
        Root = mods == "" ? game : Path.GetDirectoryName(mods);
    }

    // A folder from savedatapath.txt, "" if it is not there. The path can be in the code page of Windows.
    static string Named(string file, string name)
    {
        if (!File.Exists(file)) return "";
        byte[] all = Host.Read(file);
        foreach (Encoding code in new[] { Encoding.UTF8, Encoding.Default })
        {
            string path = Regex.Match(code.GetString(all), name + @":\s*([^\r\n]+)").Groups[1].Value.Trim().Replace('/', '\\').TrimEnd('\\');
            if (path != "" && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Directory.Exists(path)) return path;
        }
        return "";
    }

    // Where a mod's data can be: the place written to last, or the usual one.
    public string Data(string mod)
    {
        string best = Path.Combine(Root, "data", mod);
        DateTime time = DateTime.MinValue;
        foreach (string root in new[] { Root, game, Save })
        {
            string folder = Path.Combine(root, "data", mod), file = Unlocked.Newest(folder, "save*.dat");
            if (file == null || File.GetLastWriteTimeUtc(file) <= time) continue;
            best = folder;
            time = File.GetLastWriteTimeUtc(file);
        }
        return best;
    }
}
