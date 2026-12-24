// Start with Windows. Nothing is installed: everything stays in the folder of the tool.
using System;
using System.IO;
using System.Reflection;

namespace ModKitty
{
    public static class Setup
    {
        // Can be changed by the tests.
        public static string ShortcutFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), App.Name + ".lnk");
        public static string Program;
        static string Target { get { return Program ?? App.Exe; } }

        static object Call(object item, string name, BindingFlags kind, params object[] values) { return item.GetType().InvokeMember(name, kind, null, item, values); }
        static object Shortcut() { return Call(Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")), "CreateShortcut", BindingFlags.InvokeMethod, ShortcutFile); }
        static string TargetOf(object shortcut) { return (string)Call(shortcut, "TargetPath", BindingFlags.GetProperty); }

        // Another copy of the tool may be the one that starts with Windows.
        public static bool StartsWithWindows() { return File.Exists(ShortcutFile) && TargetOf(Shortcut()).Equals(Target, StringComparison.OrdinalIgnoreCase); }

        public static void SetStartWithWindows(bool enabled)
        {
            if (!enabled) { if (StartsWithWindows()) File.Delete(ShortcutFile); return; }
            object shortcut = Shortcut();
            Action<string, string> set = (name, value) => Call(shortcut, name, BindingFlags.SetProperty, value);
            set("TargetPath", Target);
            set("Arguments", "");
            set("WorkingDirectory", "");
            set("IconLocation", Target + ",0");
            Call(shortcut, "Save", BindingFlags.InvokeMethod);
        }

        // The folder of the tool may have been moved.
        public static void RepairStartWithWindows() { if (File.Exists(ShortcutFile) && !File.Exists(TargetOf(Shortcut()))) SetStartWithWindows(true); }

        // The update from version 1 only accepts a package with src\Core.ps1 and assets, see dev\release\pack.ps1. They are not used.
        public static void RemoveCompatibilityFiles()
        {
            foreach (string name in new[] { @"src\Core.ps1", @"assets\empty.txt" })
            {
                string file = Path.Combine(App.RootDir, name), folder = Path.GetDirectoryName(file);
                if (!File.Exists(file) || !File.ReadAllText(file).StartsWith("# Compatibility file", StringComparison.Ordinal)) continue;
                File.Delete(file);
                if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
            }
        }
    }
}
