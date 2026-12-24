// Adds a mod from a zip or a folder, removes one, and replaces files of mods or of the tool.
//
// A package holds one folder with the id of the mod as its name, and mod.json in it. dev\release\pack-mod.ps1 makes it.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace ModKitty
{
    public sealed class Part { public string From, To; }   // To: below the folder of the tool

    public static class Package
    {
        public static string OldVersion { get { return Path.Combine(App.RootDir, "old-version"); } }
        public static string NewTempFolder() { return Path.Combine(Path.GetTempPath(), App.Name + "-" + Guid.NewGuid()); }

        // The highest mod.json, at most three folders down. Deeper ones belong to the mod itself.
        static Mod Find(string folder)
        {
            var level = new List<string> { folder };
            var files = new List<string>();
            for (int depth = 0; depth <= 3 && files.Count == 0; depth++)
            {
                files = level.Select(item => Path.Combine(item, "mod.json")).Where(File.Exists).ToList();
                level = level.SelectMany(Directory.GetDirectories).ToList();
            }
            if (files.Count != 1) throw new InvalidDataException(files.Count + " mods found");
            return Mod.Read(Path.GetDirectoryName(files[0]));
        }

        // The mod in an unpacked package
        public static Mod Read(string folder)
        {
            Mod mod = Find(Path.GetFullPath(folder).TrimEnd('\\'));
            if (!mod.Valid) throw new InvalidDataException("mod.json is not valid");
            if (!Regex.IsMatch(mod.Id, "^[a-z0-9][a-z0-9.-]{0,60}$", RegexOptions.IgnoreCase)) throw new InvalidDataException("the folder name '" + mod.Id + "' cannot be used");
            if (Regex.IsMatch(mod.Program, @"[\\/:]") || !File.Exists(Path.Combine(mod.Folder, mod.Program))) throw new InvalidDataException("the program '" + mod.Program + "' is missing");
            return mod;
        }

        // Each part of the mod is replaced as a whole. Other things in its folder stay.
        public static IEnumerable<Part> PartsOf(Mod mod)
        {
            return Directory.GetFileSystemEntries(mod.Folder).Select(item => new Part { From = item, To = @"mods\" + mod.Id + "\\" + Path.GetFileName(item) });
        }

        // If anything fails, the old files are put back. The running program can be moved, but only deleted after it has ended (see Program.cs).
        public static void Install(IEnumerable<Part> parts)
        {
            Files.Remove(OldVersion);
            var done = new List<string>();
            Func<string, string> targetOf = to => Path.Combine(App.RootDir, to), oldOf = to => Path.Combine(OldVersion, to);
            try
            {
                foreach (Part part in parts)
                {
                    string target = targetOf(part.To), old = oldOf(part.To);
                    Directory.CreateDirectory(Path.GetDirectoryName(old));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (Files.Exists(target)) Directory.Move(target, old);   // also moves a file; all or nothing
                    done.Add(part.To);
                    Files.Copy(part.From, target);
                }
            }
            catch
            {
                foreach (string to in done)
                {
                    Files.Remove(targetOf(to));
                    if (Files.Exists(oldOf(to))) Directory.Move(oldOf(to), targetOf(to));
                }
                Files.Remove(OldVersion);
                throw;
            }
        }

        public static void RemoveOldVersion() { Log.Try("Removing the old version", () => Files.Remove(OldVersion)); }

        // Replaced in the tests
        public static Func<Mod, Mod, bool> Confirm = (mod, old) => MessageBox.Show(Ui.Owner,
            (old != null ? Strings.T("ImportReplace", mod.Title, old.Version, mod.Version) : Strings.T("ImportNew", mod.Title, mod.Version)) + "\n\n" + Strings.T("ImportTrust"),
            App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        public static Action<string> Recycle = path =>
        {
            if (Directory.Exists(path)) FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            else FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        };

        public static void Import(string path)
        {
            string temp = NewTempFolder();
            try
            {
                Mod mod;
                try
                {
                    bool isFolder = Directory.Exists(path);
                    if (!isFolder) ZipFile.ExtractToDirectory(path, temp);
                    mod = Read(isFolder ? path : temp);
                    if (mod.Folder.Equals(Path.GetFullPath(temp), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the mod is not in a folder of its own");
                }
                catch (Exception error)
                {
                    Log.Write(Path.GetFileName(path) + " could not be imported: " + error.Message);
                    Ui.Message(Strings.T("ImportInvalid"));
                    return;
                }
                if (!mod.Folder.Equals(Path.Combine(App.ModsDir, mod.Id), StringComparison.OrdinalIgnoreCase))   // otherwise it is already there
                {
                    if (!Confirm(mod, Mods.Find(mod.Id))) return;
                    try
                    {
                        Mods.Stop(mod.Id);
                        Install(PartsOf(mod));
                        RemoveOldVersion();
                        Log.Write(mod.Id + ": imported version " + mod.Version);
                    }
                    catch (Exception error)
                    {
                        Log.Write(mod.Id + ": could not be imported: " + error.Message);
                        Ui.Message(Strings.T("ImportFailed"));
                        return;
                    }
                }
                ModListForm.Reload(mod.Id);
            }
            finally { Log.Try("Removing the unpacked files", () => Files.Remove(temp)); }
        }

        public static void Select()
        {
            using (var dialog = new OpenFileDialog { Title = Strings.T("ImportTitle"), Filter = Strings.T("PackageFiles") + "|*.zip", Multiselect = true })
                if (dialog.ShowDialog(Ui.Owner) == DialogResult.OK) foreach (string file in dialog.FileNames) Import(file);
        }

        // The question comes after the drop, so that the Explorer does not wait for it.
        public static void EnableDrop(Form form)
        {
            form.AllowDrop = true;
            form.DragEnter += (sender, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            form.DragDrop += (sender, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) form.BeginInvoke((Action)(() => Log.Try("Importing a mod", () => { Ui.Owner.Activate(); foreach (string file in files) Import(file); })));
            };
        }

        // What a mod has saved: mod-data\<id>.* and the files named in "data" of its mod.json
        static IEnumerable<string> DataOf(Mod mod)
        {
            if (!Directory.Exists(App.ModDataDir)) return new string[0];
            return Directory.GetFiles(App.ModDataDir).Where(file => mod.Data.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)
                || Path.GetFileNameWithoutExtension(file).Equals(mod.Id, StringComparison.OrdinalIgnoreCase));
        }

        public static void Remove(Mod mod, bool withData)
        {
            try
            {
                Mods.Stop(mod.Id);
                Recycle(mod.Folder);
                if (withData)
                {
                    foreach (string file in DataOf(mod)) Recycle(file);
                    App.Settings.Mods.Remove(mod.Id);
                    App.Settings.Save();
                }
                Log.Write(mod.Id + ": removed" + (withData ? " with its data" : ""));
            }
            catch (Exception error)
            {
                Log.Write(mod.Id + ": could not be removed: " + error.Message);
                Ui.Message(Strings.T("RemoveFailed"));
            }
            ModListForm.Reload();
        }
    }
}
