// Reads the mods and runs the enabled ones while their game is open.
//
// mods\<id>\mod.json: name, game, version, description, keys, process (game, without .exe), program, options, files
// Also repository (where newer versions are, see Updater.cs), data (files in mod-data, besides <id>.*) and leftover (shown when it is removed).
// "steam" is the app id of the game, to see whether it is installed.
// "files" lists things beside the game's exe, for process names that other games use too.
// The program gets "--<option> <value>" for each option and "--parent <process id>".
// It should close itself when the game or the parent ends.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ModKitty
{
    public sealed class Choice { public object Value; public string Text; }

    public sealed class ModOption
    {
        public string Name, Text, Type;
        public object Default;
        public List<Choice> Choices;
        public bool IsCheck { get { return Type == "check"; } }
    }

    public sealed class Mod
    {
        public string Id, Folder, Name, Game = "", Version = "", Description = "", Keys = "", Process = "", Program = "", Steam = "", Repository = "", Leftover = "";
        public List<ModOption> Options = new List<ModOption>();
        public List<string> Files = new List<string>(), Data = new List<string>();
        public bool Valid;
        public string Title { get { return Game == "" ? Name : Strings.T("ModTitle", Game, Name); } }

        public static Mod Read(string folder)
        {
            var mod = new Mod { Id = Path.GetFileName(folder), Folder = folder, Name = Path.GetFileName(folder) };
            try
            {
                var info = Json.Read(File.ReadAllText(Path.Combine(folder, "mod.json")));
                foreach (string name in new[] { "name", "game", "process", "program" }) if (Json.Text(info, name) == "") throw new InvalidDataException("'" + name + "' is missing");
                mod.Name = Json.Text(info, "name"); mod.Game = Json.Text(info, "game"); mod.Version = Json.Text(info, "version");
                mod.Description = Json.Text(info, "description"); mod.Keys = Json.Text(info, "keys");
                mod.Process = Regex.Replace(Json.Text(info, "process"), @"\.exe$", "", RegexOptions.IgnoreCase); mod.Program = Json.Text(info, "program");
                mod.Steam = Json.Text(info, "steam"); mod.Repository = Json.Text(info, "repository"); mod.Leftover = Json.Text(info, "leftover");
                mod.Files = Json.List(info, "files").Select(Convert.ToString).ToList();
                mod.Data = Json.List(info, "data").Select(Convert.ToString).ToList();
                foreach (object item in Json.List(info, "options"))
                {
                    var option = new ModOption { Name = Json.Text(item, "name"), Text = Json.Text(item, "text"), Type = Json.Text(item, "type"), Default = Json.Get(item, "default") };
                    if (option.Name == "" || (option.Type != "check" && option.Type != "choice")) throw new InvalidDataException("option '" + option.Name + "' is not valid");
                    option.Choices = Json.List(item, "choices").Select(choice => new Choice { Value = Json.Get(choice, "value"), Text = Json.Text(choice, "text") }).ToList();
                    mod.Options.Add(option);
                }
                mod.Valid = true;
            }
            catch (Exception error) { Log.Write(mod.Id + ": mod.json could not be used: " + error.Message); }
            return mod;
        }
    }

    public sealed class Run
    {
        public int GameId;
        public Process Process;
        public string Status = "StatusRunning";
        public bool Told;
    }

    public static class Mods
    {
        public static readonly Dictionary<string, Mod> All = new Dictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, Run> Runs = new Dictionary<string, Run>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, int> Games = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);           // mod id -> process id of its open game
        public static readonly Dictionary<string, bool> Installed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);     // mod id -> whether its game is on this computer
        static readonly Dictionary<int, bool> rightGame = new Dictionary<int, bool>();   // process id -> whether it is the right game, for mods with "files"
        public static Action<Mod, string> Notice = (mod, status) => { };

        public static bool IsOpen(string id) { return Games.ContainsKey(id); }
        public static bool IsInstalled(string id) { bool known; return !Installed.TryGetValue(id, out known) || known; }
        public static Mod Find(string id) { Mod mod; return id != null && All.TryGetValue(id, out mod) ? mod : null; }
        public static Run RunOf(string id) { Run run; return Runs.TryGetValue(id, out run) ? run : null; }
        public static bool IsEnabled(Mod mod) { return App.Settings.Of(mod.Id).Enabled; }

        public static void Load()
        {
            All.Clear();
            foreach (string folder in Directory.GetDirectories(App.ModsDir)) if (File.Exists(Path.Combine(folder, "mod.json"))) { Mod mod = Mod.Read(folder); All[mod.Id] = mod; }
            foreach (string id in Runs.Keys.ToList()) if (Find(id) == null || !Find(id).Valid) Stop(id);
            foreach (string id in Games.Keys.ToList()) if (Find(id) == null) Games.Remove(id);
            UpdateInstalled();
        }

        // Whether the game is installed

        // The "steamapps" folders of all Steam libraries, or nothing when one of them cannot be read, such as on a drive that is not connected.
        public static Func<string[]> SteamFolders = ReadSteamFolders;
        public static string[] ReadSteamFolders()
        {
            string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            if (string.IsNullOrEmpty(steam)) return new string[0];
            string list = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (!File.Exists(list)) return new string[0];
            string[] folders = Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"").Cast<Match>().Select(match => match.Groups[1].Value.Replace(@"\\", @"\") + @"\steamapps").ToArray();
            return folders.All(Directory.Exists) ? folders : new string[0];
        }

        // Only a game that is surely missing counts as not installed.
        static bool TestInstalled(Mod mod, string[] steamFolders)
        {
            if (!mod.Valid || IsOpen(mod.Id)) return true;
            ModSettings settings;
            string path = App.Settings.Mods.TryGetValue(mod.Id, out settings) ? settings.Path : "";
            if (path != "" && (File.Exists(path) || !Directory.Exists(Path.GetPathRoot(path)))) return true;
            if (mod.Steam == "") return path == "";
            return steamFolders.Length == 0 || steamFolders.Any(folder => File.Exists(Path.Combine(folder, "appmanifest_" + mod.Steam + ".acf")));
        }

        public static void UpdateInstalled()
        {
            string[] folders = new string[0];
            Log.Try("Reading the Steam libraries", () => folders = SteamFolders() ?? new string[0]);
            Installed.Clear();
            foreach (Mod mod in All.Values)
            {
                bool installed = true;
                Log.Try("Looking for the game of " + mod.Id, () => installed = TestInstalled(mod, folders));
                Installed[mod.Id] = installed;
            }
        }

        // A game that was not started by Steam is found again by its last place.
        static void SaveGamePath(Mod mod, int gameId)
        {
            Installed[mod.Id] = true;
            string path = Processes.PathOf(gameId);
            ModSettings settings = App.Settings.Of(mod.Id);
            if (path == null || settings.Path == path) return;   // the game may be just starting
            settings.Path = path;
            App.Settings.Save();
        }

        // Options

        static string TextOf(object value) { return value is bool ? ((bool)value ? "true" : "false") : Convert.ToString(value, CultureInfo.InvariantCulture); }

        // A saved choice that the mod no longer offers falls back to the default.
        public static object OptionValue(Mod mod, ModOption option)
        {
            object value;
            if (!App.Settings.Of(mod.Id).Options.TryGetValue(option.Name, out value)) value = option.Default;
            if (option.IsCheck) return value is bool ? (bool)value : value != null && TextOf(value) != "" && TextOf(value) != "0";
            return option.Choices.Any(choice => TextOf(choice.Value).Equals(TextOf(value), StringComparison.OrdinalIgnoreCase)) ? value : option.Default;
        }

        public static void SetEnabled(Mod mod, bool enabled)
        {
            App.Settings.Of(mod.Id).Enabled = enabled;
            App.Settings.Save();
            Log.Write(mod.Id + ": enabled = " + enabled);
            Stop(mod.Id);
            UpdateRuns();
        }

        // Restarts a running mod, so the new value is used at once.
        public static void SetOption(Mod mod, string name, object value)
        {
            App.Settings.Of(mod.Id).Options[name] = value;
            App.Settings.Save();
            Stop(mod.Id);
            UpdateRuns();
        }

        // Running

        static string ArgumentsOf(Mod mod)
        {
            var arguments = mod.Options.Select(option => "--" + option.Name + " \"" + TextOf(OptionValue(mod, option)).Replace("\"", "") + "\"");
            return string.Join(" ", arguments.Concat(new[] { "--parent " + Process.GetCurrentProcess().Id }));
        }

        static void Start(Mod mod, int gameId)
        {
            Run run = Runs[mod.Id] = new Run { GameId = gameId };
            try
            {
                run.Process = Process.Start(new ProcessStartInfo { FileName = Path.Combine(mod.Folder, mod.Program), Arguments = ArgumentsOf(mod),
                    WorkingDirectory = mod.Folder, UseShellExecute = false });
                Log.Write(mod.Id + ": started with " + mod.Process + " (" + gameId + ")");
            }
            catch (Exception error)
            {
                run.Status = "StatusFailed";
                Log.Write(mod.Id + ": could not be started: " + error.Message);
            }
        }

        public static void Stop(string id)
        {
            Run run = RunOf(id);
            if (run == null) return;
            Runs.Remove(id);
            if (run.Process == null) return;
            try { if (!run.Process.HasExited) { run.Process.Kill(); run.Process.WaitForExit(3000); } }
            catch (Exception error) { Log.Write(id + ": could not be stopped: " + error.Message); }
            run.Process.Dispose();
        }

        // Not remembered when the folder cannot be read, because the game may be just starting.
        static bool HasFiles(int id, List<string> files)
        {
            bool right;
            if (rightGame.TryGetValue(id, out right)) return right;
            string path = Processes.PathOf(id);
            if (path == null) return false;
            string folder = Path.GetDirectoryName(path);
            return rightGame[id] = files.All(file => ModKitty.Files.Exists(Path.Combine(folder, file)));
        }
        public static void ForgetChecks() { rightGame.Clear(); }

        // The known one stays the game while it is open, also when there is a second process with this name.
        public static int GameIdOf(IEnumerable<int> processes, List<string> files, int known)
        {
            List<int> ids = processes.Where(id => files.Count == 0 || HasFiles(id, files)).ToList();
            return known != 0 && ids.Contains(known) ? known : ids.FirstOrDefault();
        }

        // A mod that ended by itself is not started again until the game restarts or the user changes something.
        public static void UpdateRuns()
        {
            var open = Processes.Named(All.Values.Where(mod => mod.Valid).Select(mod => mod.Process));
            var ids = new HashSet<int>(open.Values.SelectMany(list => list));
            foreach (int id in rightGame.Keys.ToList()) if (!ids.Contains(id)) rightGame.Remove(id);
            foreach (Mod mod in All.Values.ToList())
            {
                if (!mod.Valid) continue;
                int known, gameId;
                Games.TryGetValue(mod.Id, out known);
                gameId = GameIdOf(open[mod.Process], mod.Files, known);
                if (gameId == 0) Games.Remove(mod.Id); else Games[mod.Id] = gameId;
                if (gameId != 0 && (gameId != known || App.Settings.Of(mod.Id).Path == "")) Log.Try("Saving the place of the game", () => SaveGamePath(mod, gameId));
                int wanted = IsEnabled(mod) ? gameId : 0;
                Run run = RunOf(mod.Id);
                if (run != null && run.GameId != wanted) { Stop(mod.Id); run = null; }
                if (wanted == 0) continue;
                if (run == null) Start(mod, wanted);
                else if (run.Status == "StatusRunning" && run.Process.HasExited)
                {
                    int code = run.Process.ExitCode;
                    run.Status = code == 2 ? "StatusUnsupported" : code == 3 ? "StatusDuplicate" : "StatusStopped";
                    Log.Write(mod.Id + ": ended with exit code " + code + " while the game is running");
                    if (code == 0 || run.Status == "StatusDuplicate") run.Told = true;
                }
                // One round later, because a mod may also end a moment before its game does.
                else if (run.Status != "StatusRunning" && !run.Told) { run.Told = true; Notice(mod, run.Status); }
            }
        }

        public static string StatusOf(Mod mod)
        {
            if (!mod.Valid) return "StatusInvalid";
            if (!IsEnabled(mod)) return "StatusOff";
            Run run = RunOf(mod.Id);
            return run != null ? run.Status : "StatusWaiting";
        }
    }

    public static class Processes
    {
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder path, ref uint size);

        // The open processes with these names (without .exe). One list for all, because each takes about 12 ms; a Toolhelp snapshot takes longer.
        public static Dictionary<string, List<int>> Named(IEnumerable<string> names)
        {
            var found = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names) found[name] = new List<int>();
            foreach (Process process in Process.GetProcesses())
                using (process)
                {
                    List<int> ids;
                    if (found.TryGetValue(process.ProcessName, out ids)) ids.Add(process.Id);
                }
            return found;
        }

        // Nothing when it cannot be read
        public static string PathOf(int id)
        {
            IntPtr process = OpenProcess(0x1000, false, id);
            if (process == IntPtr.Zero) return null;
            try
            {
                var path = new StringBuilder(2048);
                uint size = (uint)path.Capacity;
                return QueryFullProcessImageNameW(process, 0, path, ref size) ? path.ToString() : null;
            }
            finally { CloseHandle(process); }
        }
    }
}
