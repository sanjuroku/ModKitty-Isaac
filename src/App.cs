// Paths, settings, log and the daily copy of mod-data.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

[assembly: AssemblyTitle("ModKitty")]
[assembly: AssemblyProduct("ModKitty")]
[assembly: AssemblyDescription("Runs game mods together with their game")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion(ModKitty.App.Version + ".0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace ModKitty
{
    public static class App
    {
        public const string Name = "ModKitty";
        public const string Version = "2.0.0";

        // Can be changed by the tests.
        public static string Current = Version;
        public static string Id = Name;   // only one with the same id runs
        public static string Repository = "sanjuroku/ModKitty-Isaac";   // the GitHub repository with the releases, "owner/name"; empty: no updates of the tool

        public static string RootDir, DataDir, ModsDir, ModDataDir;
        public static Settings Settings = new Settings();

        public static string LogFile { get { return Path.Combine(DataDir, "log.txt"); } }
        public static string SettingsFile { get { return Path.Combine(DataDir, "settings.json"); } }
        public static string BackupDir { get { return Path.Combine(DataDir, "backup"); } }
        public static string Exe { get { return Path.Combine(RootDir, Name + ".exe"); } }

        public static void Initialize(string root)
        {
            RootDir = Path.GetFullPath(root).TrimEnd('\\');
            DataDir = Path.Combine(RootDir, "data");
            ModsDir = Path.Combine(RootDir, "mods");
            ModDataDir = Path.Combine(RootDir, "mod-data");
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(ModsDir);
            Settings = Settings.Read();
        }
    }

    public static class Log
    {
        // The mods write to the same file, so it may be busy for a moment. A lost line must not stop anything.
        public static void Write(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + message + "\r\n";
            for (int i = 0; i < 10; i++)
            {
                try { File.AppendAllText(App.LogFile, line, Encoding.UTF8); return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Thread.Sleep(20);
            }
        }

        // Event handlers must not throw, so their errors go to the log.
        public static void Try(string context, Action action)
        {
            try { action(); }
            catch (Exception error) { Write(context + " failed: " + error.GetBaseException().Message); }
        }

        public static void Limit()
        {
            if (!File.Exists(App.LogFile)) return;
            string[] lines = File.ReadAllLines(App.LogFile);
            if (lines.Length > 1000) File.WriteAllLines(App.LogFile, lines.Skip(lines.Length - 500), Encoding.UTF8);
        }
    }

    public static class Json
    {
        static JavaScriptSerializer Serializer { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; } }

        public static Dictionary<string, object> Read(string text)
        {
            var values = Serializer.DeserializeObject(text) as Dictionary<string, object>;
            if (values == null) throw new InvalidDataException("there is no JSON object in it");
            return values;
        }

        public static string Write(object value) { return Serializer.Serialize(value); }

        // The names are not case-sensitive.
        public static object Get(object item, string name)
        {
            var values = item as Dictionary<string, object>;
            if (values == null) return null;
            object value;
            if (values.TryGetValue(name, out value)) return value;
            return values.Where(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Value).FirstOrDefault();
        }

        public static string Text(object item, string name) { return Convert.ToString(Get(item, name), CultureInfo.InvariantCulture); }

        // One value counts as a list with one entry.
        public static List<object> List(object item, string name)
        {
            object value = Get(item, name);
            var list = value as object[] ?? new[] { value };
            return list.Where(entry => entry != null && !"".Equals(entry)).ToList();
        }
    }

    public sealed class ModSettings
    {
        public bool Enabled = true;
        public Dictionary<string, object> Options = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public string Path = "";   // exe of the game when it was last open
    }

    // data\settings.json: mod id -> its settings, "_window" with the size of the list and "_updates". The same as in the PowerShell version.
    public sealed class Settings
    {
        const string WindowKey = "_window", UpdatesKey = "_updates";
        public readonly Dictionary<string, ModSettings> Mods = new Dictionary<string, ModSettings>(StringComparer.OrdinalIgnoreCase);
        public Size? Window;
        public bool CheckUpdates = true;

        public ModSettings Of(string id)
        {
            ModSettings settings;
            if (!Mods.TryGetValue(id, out settings)) Mods[id] = settings = new ModSettings();
            return settings;
        }

        // A damaged file is replaced by the one saved before it.
        public static Settings Read()
        {
            foreach (string path in new[] { App.SettingsFile, App.SettingsFile + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try { return Read(path); }
                catch (Exception error) { Log.Write(Path.GetFileName(path) + " could not be read: " + error.Message); }
            }
            return new Settings();
        }

        // One damaged entry does not affect the others.
        static Settings Read(string path)
        {
            var settings = new Settings();
            foreach (var pair in Json.Read(File.ReadAllText(path)))
            {
                try
                {
                    if (!(pair.Value is Dictionary<string, object>)) throw new InvalidDataException("not an object");
                    if (pair.Key == WindowKey) settings.Window = new Size(Convert.ToInt32(Json.Get(pair.Value, "Width")), Convert.ToInt32(Json.Get(pair.Value, "Height")));
                    else if (pair.Key == UpdatesKey) settings.CheckUpdates = Convert.ToBoolean(Json.Get(pair.Value, "Check"));
                    else
                    {
                        var mod = new ModSettings { Enabled = Convert.ToBoolean(Json.Get(pair.Value, "Enabled")), Path = Json.Text(pair.Value, "Path") };
                        var options = Json.Get(pair.Value, "Options") as Dictionary<string, object>;
                        if (options != null) foreach (var option in options) mod.Options[option.Key] = option.Value;
                        settings.Mods[pair.Key] = mod;
                    }
                }
                catch (Exception error) { Log.Write("The settings of " + pair.Key + " are not valid: " + error.Message); }
            }
            return settings;
        }

        // Written beside the old file first, so that there is always a complete one.
        public void Save()
        {
            var lines = new List<string>();
            Action<string, object> add = (key, value) => lines.Add("    " + Json.Write(key) + ": " + Json.Write(value));
            if (Window != null) add(WindowKey, new { Width = Window.Value.Width, Height = Window.Value.Height });
            if (!CheckUpdates) add(UpdatesKey, new { Check = false });
            foreach (var mod in Mods.OrderBy(pair => pair.Key, StringComparer.Ordinal)) add(mod.Key, new { Enabled = mod.Value.Enabled, Options = mod.Value.Options, Path = mod.Value.Path });
            string file = App.SettingsFile;
            File.WriteAllText(file + ".new", "{\r\n" + string.Join(",\r\n", lines) + "\r\n}\r\n", Encoding.UTF8);
            if (File.Exists(file)) File.Replace(file + ".new", file, file + ".bak"); else File.Move(file + ".new", file);
        }
    }

    // One copy of "mod-data" a day in data\backup, only when something has changed. The newest ones are kept.
    public static class Backup
    {
        const int Count = 7;
        public static DateTime Next = DateTime.MinValue;

        public static void Tick()
        {
            DateTime now = DateTime.Now;
            if (now < Next) return;
            Next = now.AddMinutes(10);   // tried again then if a file is busy
            string from = App.ModDataDir, to = Path.Combine(App.BackupDir, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), part = Path.Combine(App.BackupDir, "new");
            if (Directory.Exists(from) && !Directory.Exists(to))
            {
                string[] old = !Directory.Exists(App.BackupDir) ? new string[0] : Directory.GetDirectories(App.BackupDir)
                    .Where(folder => Regex.IsMatch(Path.GetFileName(folder), @"^\d{4}-\d\d-\d\d$")).OrderByDescending(folder => Path.GetFileName(folder), StringComparer.Ordinal).ToArray();
                string state = StateOf(from);
                if (state != "" && !(old.Length > 0 && StateOf(old[0]) == state))
                {
                    Files.Remove(part);
                    Files.Copy(from, part);
                    Directory.Move(part, to);
                    foreach (string folder in old.Skip(Count - 1)) Files.Remove(folder);
                }
            }
            Next = now.Date.AddDays(1);
        }

        static string StateOf(string folder)
        {
            using (var sha = SHA256.Create())
                return string.Join("\n", Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                    .Select(file => file.Substring(folder.Length) + " " + Files.Hash(file, sha)));
        }
    }

    public static class Files
    {
        public static bool Exists(string path) { return File.Exists(path) || Directory.Exists(path); }

        public static string Hash(string file, HashAlgorithm sha)
        {
            using (var stream = File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        // A file, or a folder with all that is in it
        public static void Copy(string from, string to)
        {
            if (File.Exists(from)) { File.Copy(from, to); return; }
            Directory.CreateDirectory(to);
            foreach (string item in Directory.GetFileSystemEntries(from)) Copy(item, Path.Combine(to, Path.GetFileName(item)));
        }

        // Also read-only files. Links are removed, not what they lead to.
        public static void Remove(string path)
        {
            if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); return; }
            if (!Directory.Exists(path)) return;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) foreach (string item in Directory.GetFileSystemEntries(path)) Remove(item);
            Directory.Delete(path);
        }
    }

    // The texts of the windows, from Strings.txt inside the program
    public static class Strings
    {
        static readonly Dictionary<string, string> texts = Load();

        static Dictionary<string, string> Load()
        {
            var loaded = new Dictionary<string, string>();
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Strings.txt")))
                for (string line; (line = reader.ReadLine()) != null;)
                {
                    int split = line.IndexOf('=');
                    if (split > 0) loaded[line.Substring(0, split).Trim()] = line.Substring(split + 1).Trim();
                }
            return loaded;
        }

        public static string T(string key, params object[] values) { return values.Length == 0 ? texts[key] : string.Format(texts[key], values); }
    }
}
