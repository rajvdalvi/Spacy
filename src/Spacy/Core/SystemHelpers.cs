using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace Spacy.Core;

public static class Admin
{
    public static bool IsElevated
    {
        get
        {
            try
            {
                using var id = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool RestartElevated(string args = "")
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            Process.Start(new ProcessStartInfo(exe, args)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}

public static class Shell
{
    public static void Open(string pathOrUri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(pathOrUri) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    public static void Reveal(string filePath)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
            {
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}

public static class CrashLog
{
    private static string LogPath => Path.Combine(Env.Local, "Spacy", "crash.log");

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Write(ex, "domain");
        };
    }

    public static void Write(Exception ex, string context)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:u}] ({context}) {ex}\n\n");
        }
        catch
        {
        }
    }

    public static void ShowNative(Exception ex, string heading)
    {
        try
        {
            System.Windows.MessageBox.Show($"{heading}\n\n{ex.Message}", "Spacy", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
        catch
        {
        }
    }
}
