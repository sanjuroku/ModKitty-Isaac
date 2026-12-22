// ModKitty.exe: starts src\ModKitty.ps1 without showing a console window.
// Built with the compiler of Windows, in this folder:
// %SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /codepage:65001 /target:winexe /win32icon:..\assets\icon.ico /out:..\ModKitty.exe Launcher.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("ModKitty")]
[assembly: AssemblyProduct("ModKitty")]
[assembly: AssemblyDescription("Starts ModKitty")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Launcher
{
    [STAThread]
    static void Main()
    {
        string script = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "src", "ModKitty.ps1");
        if (!File.Exists(script))
        {
            MessageBox.Show("请先解压整个压缩包，再打开 ModKitty 文件夹里的 ModKitty.exe。",
                "ModKitty", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -File \"" + script + "\" -Watch",
                WorkingDirectory = Path.GetTempPath(),   // the folder can be moved or deleted
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "ModKitty", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
