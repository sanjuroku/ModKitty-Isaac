// The tray icon and the main loop.
// Built by build.ps1 with the compiler of Windows.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ModKitty
{
    public static class Program
    {
        const int TrayIconId = 7701;
        static NotifyIcon tray;
        static ToolStripMenuItem statusItem;
        static string noticeMod;
        static int cleanings;

        [STAThread]
        static void Main()
        {
            // Keeps error messages in the log English.
            Thread.CurrentThread.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("en-US");
            Ui.Prepare();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            string root = AppDomain.CurrentDomain.BaseDirectory;
            // Opened inside the zip, Windows unpacks the program alone.
            if (!new[] { "LICENSE", "README.md", "mods", "data" }.Any(name => Files.Exists(Path.Combine(root, name))))
            {
                MessageBox.Show(Strings.T("UnpackFirst"), App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { Run(root); }
            catch (Exception error)
            {
                if (App.DataDir != null) Log.Write("Unexpected error: " + error);
                MessageBox.Show(error.Message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void Run(string root)
        {
            App.Initialize(root);
            Application.ThreadException += (sender, e) => Log.Write("Unexpected error: " + e.Exception);
            Directory.SetCurrentDirectory(Path.GetTempPath());
            Ui.ResetHiddenStart();
            using (var mutex = new Mutex(false, @"Local\" + App.Id))
            {
                bool owned;
                try { owned = mutex.WaitOne(0); } catch (AbandonedMutexException) { owned = true; }
                if (!owned) { Ui.Message(Strings.T("AlreadyRunning")); return; }
                try { RunTray(); }
                finally
                {
                    foreach (string id in Mods.Runs.Keys.ToList()) Mods.Stop(id);
                    if (tray != null) tray.Dispose();
                    mutex.ReleaseMutex();
                }
            }
            if (Updater.RestartNeeded) Process.Start(App.Exe);
        }

        // Windows remembers the position of a tray icon by program and id.
        public static NotifyIcon NewTrayIcon()
        {
            var icon = new NotifyIcon { Icon = Ui.Icon, Text = App.Name };
            FieldInfo field = typeof(NotifyIcon).GetField("id", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null) field.SetValue(icon, TrayIconId); else Log.Write("The tray icon id could not be set");
            return icon;
        }

        static ToolStripMenuItem AddItem(ContextMenuStrip menu, string text, Action click = null)
        {
            var item = new ToolStripMenuItem(text);
            if (click != null) item.Click += (sender, e) => Log.Try("Menu item '" + text + "'", click);
            menu.Items.Add(item);
            return item;
        }

        static void RunTray()
        {
            Log.Try("Shortening the log", Log.Limit);
            Log.Write("Started " + App.Version);
            tray = NewTrayIcon();
            var menu = new ContextMenuStrip();
            statusItem = AddItem(menu, "");
            statusItem.Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem list = AddItem(menu, Strings.T("ModList") + "...", () => ModListForm.Open());
            list.Font = new Font(list.Font, FontStyle.Bold);
            AddItem(menu, Strings.T("CheckForUpdate"), Updater.Ask);
            AddItem(menu, Strings.T("Exit"), Application.Exit);
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseDoubleClick += (sender, e) => { if (e.Button == MouseButtons.Left) Log.Try("Opening the list", () => ModListForm.Open()); };
            tray.BalloonTipClicked += (sender, e) => Log.Try("Opening the list", () => ModListForm.Open(noticeMod));
            // Only for problems; Windows shows it at the lower right.
            Mods.Notice = (mod, status) => { noticeMod = mod.Id; tray.ShowBalloonTip(10000, mod.Title, Strings.T("Notice" + status), ToolTipIcon.Warning); };

            Log.Try("Removing old files", Setup.RemoveCompatibilityFiles);
            Mods.Load();
            Tick();
            Log.Try("Checking the automatic start", Setup.RepairStartWithWindows);
            Updater.Start();
            using (var timer = new Timer { Interval = 2000 })
            {
                timer.Tick += (sender, e) => Tick();
                timer.Start();
                Application.Run();
            }
            Log.Write("Stopped");
        }

        static void Tick()
        {
            // After an update, once the program before it has ended. Before the mods start, because files may have to be put back.
            if (!Package.HasLeftovers) cleanings = 0;
            else if (cleanings < 5) { cleanings++; Package.RemoveOldVersion(); }
            Log.Try("Checking the games", () =>
            {
                Mods.UpdateRuns();
                if (Ui.IsOpen(ModListForm.Instance)) ModListForm.Instance.UpdateStatus();
                UpdateTray();
            });
            Log.Try("Updating", Updater.Tick);
            Log.Try("Backing up mod-data", Backup.Tick);
        }

        static void UpdateTray()
        {
            string text = Strings.T("StatusCount", Mods.All.Values.Count(mod => mod.Valid && Mods.IsEnabled(mod)), Mods.Runs.Values.Count(run => run.Status == "StatusRunning"));
            if (statusItem.Text == text) return;
            statusItem.Text = text;
            tray.Text = App.Name + " " + App.Version + "\n" + text;
        }
    }
}
