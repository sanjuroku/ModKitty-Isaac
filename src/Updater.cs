// Looks for newer releases on GitHub after the start and installs them if the user agrees.
//
// The tool: App.Repository. A release has the tag "v<version>" and the file ModKitty.zip, made by dev\release\pack.ps1.
// It can hold mods too. They are updated with it, but a mod that the user removed does not come back.
// A mod: "repository" in its mod.json. The latest release there has the file <id>-<version>.zip, made by dev\release\pack-mod.ps1.
// The settings and mod-data are left alone.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ModKitty
{
    public sealed class UpdateItem { public string Id = "", Title, Repository, Old, Version, Url, Hash, Notes; }   // Id is empty for the tool

    public static class Updater
    {
        sealed class Answer { public string Repository, Problem; public Dictionary<string, object> Release; }

        // Can be changed by the tests.
        public static string ReleaseApi = "https://api.github.com/repos/{0}/releases/latest", ReleasePage = "https://github.com/{0}/releases/latest",
            ReleaseFiles = "https://github.com/{0}/releases/download/";
        public static int RetrySeconds = 60;   // the network may not be ready right after Windows starts
        const int Attempts = 3;

        public static List<UpdateItem> Items = new List<UpdateItem>();
        public static int Attempt;
        public static DateTime NextCheck = DateTime.MaxValue;
        public static bool Asked, RestartNeeded;
        public static UpdateForm Window;
        public static string Folder;
        static Task<List<Answer>> check;
        static Task download;
        public static bool Busy { get { return check != null || download != null; } }

        sealed class Client : WebClient
        {
            readonly int seconds;
            public Client(int seconds) { this.seconds = seconds; Encoding = Encoding.UTF8; }
            protected override WebRequest GetWebRequest(Uri address)
            {
                var request = (HttpWebRequest)base.GetWebRequest(address);
                request.UserAgent = App.Name;
                request.Timeout = request.ReadWriteTimeout = seconds * 1000;
                return request;
            }
        }

        // Both run in the background, so a slow connection never blocks the windows.
        static List<Answer> ReadReleases(List<string> repositories, string address)
        {
            var answers = new List<Answer>();
            foreach (string repository in repositories)
            {
                var answer = new Answer { Repository = repository };
                try { using (var client = new Client(20)) answer.Release = Json.Read(client.DownloadString(string.Format(address, repository))); }
                catch (Exception error) { answer.Problem = error.GetBaseException().Message; }
                answers.Add(answer);
            }
            return answers;
        }

        static void GetPackages(List<UpdateItem> items, string folder)
        {
            for (int i = 0; i < items.Count; i++)
            {
                string target = Path.Combine(folder, i.ToString()), package = Path.Combine(target, "package.zip");
                Directory.CreateDirectory(target);
                using (var client = new Client(60)) client.DownloadFile(items[i].Url, package);
                using (var sha = SHA256.Create()) if (!Files.Hash(package, sha).Equals(items[i].Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download is damaged.");
                ZipFile.ExtractToDirectory(package, Path.Combine(target, "files"));
            }
        }

        // Each one once, the tool first.
        static List<string> Repositories()
        {
            return new[] { App.Repository }.Concat(Mods.All.Values.Where(mod => mod.Valid).Select(mod => mod.Repository)).Where(name => Regex.IsMatch(name, @"^[\w.-]+/[\w.-]+$")).Distinct().ToList();
        }

        public static void Start() { if (App.Settings.CheckUpdates && Repositories().Count > 0 && !Directory.Exists(Path.Combine(App.RootDir, ".git"))) NextCheck = DateTime.Now; }

        // From the menu: always gives an answer.
        public static void Ask()
        {
            if (Repositories().Count == 0) { Ui.Message(Strings.T("UpdateNoSource")); return; }
            if (Ui.IsOpen(Window)) { Window.Activate(); return; }
            Asked = true;
            Window = null;
            if (!Busy) { Attempt = 0; NextCheck = DateTime.Now; }
        }

        // Called with every round of the main loop
        public static void Tick()
        {
            if (check != null)
            {
                if (!check.IsCompleted) return;
                List<Answer> answers = check.IsFaulted ? new List<Answer>() : check.Result;
                check = null;
                CompleteCheck(answers);
            }
            else if (download != null)
            {
                if (!download.IsCompleted) return;
                Exception problem = download.Exception;
                download = null;
                CompleteDownload(problem);
            }
            else if (DateTime.Now >= NextCheck)
            {
                NextCheck = DateTime.MaxValue;
                Attempt++;
                List<string> repositories = Repositories();
                string address = ReleaseApi;
                check = Task.Run(() => ReadReleases(repositories, address));
            }
            else if (Items.Count > 0 && Window == null && (Asked || Mods.Games.Count == 0))   // never by itself during a game
            {
                Asked = false;
                Window = new UpdateForm(Items);
                Window.Show();
                Window.Activate();
            }
        }

        static Version Parse(string text) { Version version; return Version.TryParse(text, out version) ? version : null; }

        // The newest file of the release that the pattern finds, if it is newer than the old one.
        static UpdateItem NewerFile(Answer answer, string pattern, string old)
        {
            UpdateItem best = null;
            foreach (object asset in Json.List(answer.Release, "assets"))
            {
                string name = Json.Text(asset, "name"), url = Json.Text(asset, "browser_download_url"), digest = Json.Text(asset, "digest");
                Match match = Regex.Match(name, pattern, RegexOptions.IgnoreCase);
                if (!match.Success) continue;
                string version = match.Groups[1].Success ? match.Groups[1].Value : Regex.Replace(Json.Text(answer.Release, "tag_name"), "^v", "", RegexOptions.IgnoreCase);
                if (Parse(version) == null || Parse(version) <= Parse(old) || (best != null && Parse(version) <= Parse(best.Version))) continue;
                if (!url.StartsWith(string.Format(ReleaseFiles, answer.Repository), StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(digest, "^sha256:[0-9a-f]{64}$", RegexOptions.IgnoreCase))
                {
                    Log.Write(name + " " + version + " cannot be used");
                    continue;
                }
                best = new UpdateItem { Repository = answer.Repository, Old = old, Version = version, Url = url, Hash = digest.Substring(7),
                    Notes = Regex.Replace(Json.Text(answer.Release, "body").Trim(), "\r?\n", "\r\n") };
            }
            return best;
        }

        static List<UpdateItem> FindUpdates(List<Answer> answers)
        {
            var found = new List<UpdateItem>();
            foreach (Answer answer in answers.Where(answer => answer.Release != null))
            {
                if (answer.Repository == App.Repository)
                {
                    UpdateItem item = NewerFile(answer, "^" + App.Name + @"\.zip$", App.Current);
                    if (item != null) { item.Title = App.Name; found.Add(item); continue; }   // it brings its mods along
                }
                foreach (Mod mod in Mods.All.Values.Where(mod => mod.Valid && mod.Repository == answer.Repository))
                {
                    UpdateItem item = NewerFile(answer, "^" + Regex.Escape(mod.Id) + @"-(\d+(?:\.\d+){1,3})\.zip$", mod.Version);
                    if (item != null) { item.Id = mod.Id; item.Title = mod.Title; found.Add(item); }
                }
            }
            return found;
        }

        static string NameOf(UpdateItem item) { return item.Id == "" ? App.Name : item.Id; }

        static void CompleteCheck(List<Answer> answers)
        {
            bool asked = Asked;
            foreach (Answer answer in answers.Where(answer => answer.Problem != null)) Log.Write("Looking for a new version failed (" + answer.Repository + "): " + answer.Problem);
            Items = FindUpdates(answers);
            if (Items.Count > 0) { Log.Write("Available: " + string.Join(", ", Items.Select(item => NameOf(item) + " " + item.Version))); return; }
            Asked = false;
            // A mod may have no release yet. The first one asked is the tool, so without its answer there is no connection.
            if (answers.Count == 0 || answers[0].Problem != null)
            {
                if (asked) Ui.Message(Strings.T("UpdateNoAnswer"));
                else if (Attempt < Attempts) NextCheck = DateTime.Now.AddSeconds(RetrySeconds);
            }
            else if (asked) Ui.Message(Strings.T("UpdateNone", App.Current));
        }

        public static void StartDownload()
        {
            Window.SetText(Strings.T("UpdateDownloading"), false);
            string folder = Folder = Package.NewTempFolder();
            List<UpdateItem> items = Items;
            download = Task.Run(() => GetPackages(items, folder));
        }

        static void CompleteDownload(Exception problem)
        {
            try
            {
                if (!Ui.IsOpen(Window)) return;   // closed meanwhile: not now
                if (problem != null) throw problem.GetBaseException();
                Install();
            }
            catch (Exception error)
            {
                Log.Write("The update failed: " + error.Message);
                Window.SetText(Strings.T("UpdateFailed"), true);
                return;
            }
            finally { Log.Try("Removing the download", () => Files.Remove(Folder)); }
            foreach (UpdateItem item in Items) Log.Write(NameOf(item) + ": updated from " + item.Old + " to " + item.Version);
            if (Items.Any(item => item.Id == ""))
            {
                RestartNeeded = true;   // the new program removes the old one
                Application.Exit();
                return;
            }
            Package.RemoveOldVersion();
            Items = new List<UpdateItem>();
            Window.Close();
            ModListForm.Reload();
            Ui.Message(Strings.T("UpdateDone"));
        }

        // All packages together: either everything is replaced or nothing.
        static void Install()
        {
            var parts = new List<Part>();
            for (int i = 0; i < Items.Count; i++)
            {
                UpdateItem item = Items[i];
                string files = Path.Combine(Folder, i.ToString(), "files");
                if (item.Id == "") { parts.AddRange(ToolParts(Path.Combine(files, App.Name), item.Version)); continue; }
                Mod mod = Package.Read(files);
                if (mod.Id != item.Id || mod.Version != item.Version) throw new InvalidDataException("The download is not the expected mod.");
                if (Mods.Find(mod.Id) != null) parts.AddRange(Package.PartsOf(mod));   // not when it was removed meanwhile
            }
            // Their programs could not be replaced; they start again by themselves.
            foreach (string id in Mods.Runs.Keys.ToList()) if (Items.Any(item => item.Id == "" || item.Id == id)) Mods.Stop(id);
            Package.Install(parts);
        }

        static List<Part> ToolParts(string source, string version)
        {
            string program = Path.Combine(source, App.Name + ".exe");
            if (!File.Exists(program)) throw new InvalidDataException("The download is incomplete: " + App.Name + ".exe");
            Version inside = AssemblyName.GetAssemblyName(program).Version, wanted = Parse(version);
            if (inside.Major != wanted.Major || inside.Minor != wanted.Minor || inside.Build != Math.Max(0, wanted.Build)) throw new InvalidDataException("The download is not the expected version.");

            var parts = new List<Part>();
            foreach (string item in Directory.GetFileSystemEntries(source))
            {
                string name = Path.GetFileName(item);
                if (name.Equals("mods", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string folder in Directory.GetDirectories(item))
                    {
                        Mod mod = Mod.Read(folder), here = Mods.Find(mod.Id);
                        if (here != null && !(Parse(here.Version) > Parse(mod.Version))) parts.AddRange(Package.PartsOf(mod));   // not a removed one, and not an older version
                    }
                }
                else if (new[] { "src", "assets", "data", "mod-data" }.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;   // the first two are only for the update from version 1
                else if (name != "README.md" || !Directory.Exists(Path.Combine(App.RootDir, "dev"))) parts.Add(new Part { From = item, To = name });   // a development copy has its own readme
            }
            return parts;
        }

        public static void Reset()   // for the tests
        {
            check = null; download = null; Items = new List<UpdateItem>(); Attempt = 0; Asked = false; NextCheck = DateTime.MaxValue;
            if (Window != null) Window.Dispose();
            Window = null;
        }
    }

    public sealed class UpdateForm : Form
    {
        public readonly Label Info;
        public readonly TextBox Notes;
        public readonly Button Install;

        public UpdateForm(List<UpdateItem> items)
        {
            FlowLayoutPanel stack = Ui.BeginDialog(this, Strings.T("UpdateTitle") + " - " + App.Name);
            StartPosition = FormStartPosition.CenterScreen;
            UpdateItem tool = items.FirstOrDefault(item => item.Id == "");
            bool onlyTool = tool != null && items.Count == 1;
            Info = Ui.Label(stack, onlyTool ? Strings.T("UpdateAvailable", tool.Version, App.Current) : Strings.T("UpdateSeveral"), 420, true);
            if (!onlyTool) Ui.Label(stack, string.Join("\n", items.Select(item => Strings.T("UpdateLine", item.Title, item.Old, item.Version))), 420, false);
            Ui.Note(stack, Strings.T(tool != null ? "UpdateNote" : "UpdateModNote"), 420);
            string notes = string.Join("\r\n\r\n", items.GroupBy(item => item.Repository).Where(group => group.First().Notes != "")
                .Select(group => (items.Count > 1 ? string.Join("、", group.Select(item => item.Title)) + "\r\n" : "") + group.First().Notes));
            if (notes != "")
                Notes = Ui.Add(stack, new TextBox { Text = notes, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                    BackColor = Color.White, Size = new Size(420, 130), Margin = new Padding(6, 8, 3, 6), TabStop = false });
            FlowLayoutPanel buttons = Ui.Row(stack);
            buttons.Anchor = AnchorStyles.Right;
            Ui.Button(buttons, Strings.T("UpdatePage"), () =>
            {
                foreach (string repository in items.Select(item => item.Repository).Distinct())
                    Process.Start(string.Format(Updater.ReleasePage, repository));
            });
            Install = Ui.Button(buttons, Strings.T("UpdateNow"), Updater.StartDownload);
            Button later = Ui.Button(buttons, Strings.T("UpdateLater"), Close);
            CancelButton = later;
            ActiveControl = later;   // a key pressed by chance must not start the update
            Ui.Complete(this);
        }

        public void SetText(string text, bool canInstall)
        {
            Info.Text = text;
            Install.Enabled = canInstall;
        }
    }
}
