using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Spacy.Core;

public static class Hibernation
{
    public static string FilePath => Path.Combine(Env.SystemRoot, "hiberfil.sys");
    public static bool IsOn => FileSize() > 0;

    public static long FileSize()
    {
        try
        {
            var opts = new EnumerationOptions { AttributesToSkip = FileAttributes.None, IgnoreInaccessible = true, RecurseSubdirectories = false };
            foreach (long len in new FileSystemEnumerable<long>(Env.SystemRoot, (ref FileSystemEntry e) => e.Length, opts)
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && e.FileName.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase)
            })
            {
                return len;
            }
        }
        catch
        {
        }
        return 0;
    }

    public static async Task<bool> SetAsync(bool on)
    {
        try
        {
            using Process? p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), on ? "/hibernate on" : "/hibernate off")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            });
            if (p == null) return false;
            await p.WaitForExitAsync();
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}

public static class Steam
{
    private const string RedistributablesAppId = "228980";

    public static string? Root()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam");
            if (key?.GetValue("SteamPath") is string path && Directory.Exists(path))
                return Path.GetFullPath(path.Replace('/', '\\'));
        }
        catch
        {
        }
        string fallback = Path.Combine(Env.ProgramFilesX86, "Steam");
        return Directory.Exists(fallback) ? fallback : null;
    }

    public static List<string> Libraries()
    {
        string? root = Root();
        if (root == null) return new List<string>();
        var list = new List<string> { root };
        try
        {
            string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    list.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
        }
        catch
        {
        }
        return list.Where(Directory.Exists).Select(p => Path.GetFullPath(p).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<SteamGame> Games()
    {
        var games = new List<SteamGame>();
        foreach (string lib in Libraries())
        {
            string steamapps = Path.Combine(lib, "steamapps");
            List<string> manifests;
            try { manifests = Directory.EnumerateFiles(steamapps, "appmanifest_*.acf").ToList(); }
            catch { continue; }

            foreach (string mf in manifests)
            {
                try
                {
                    string text = File.ReadAllText(mf);
                    string? appId = Field(text, "appid");
                    string? name = Field(text, "name");
                    string? dir = Field(text, "installdir");
                    string? playedStr = Field(text, "LastPlayed");
                    if (appId == null || name == null || dir == null || playedStr == null || appId == RedistributablesAppId)
                        continue;

                    long.TryParse(Field(text, "SizeOnDisk"), out long size);
                    DateTime? played = long.TryParse(playedStr, out long unix) && unix > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime
                        : null;

                    games.Add(new SteamGame(appId, name, size, played, Path.Combine(steamapps, "common", dir)));
                }
                catch
                {
                }
            }
        }
        return games;
    }

    private static string? Field(string text, string key)
    {
        var m = Regex.Match(text, $"\"{key}\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
}

public static class CacheFinder
{
    public static IEnumerable<string> ChromiumCachesUnder(string root)
    {
        if (!Directory.Exists(root)) yield break;
        yield return Path.Combine(root, "ShaderCache");
        yield return Path.Combine(root, "GrShaderCache");
        yield return Path.Combine(root, "GraphiteDawnCache");

        string[] subs;
        try { subs = Directory.GetDirectories(root); }
        catch { yield break; }

        foreach (string sub in subs)
        {
            string name = Path.GetFileName(sub);
            if (name == "Default" || name == "Guest Profile" || name.StartsWith("Profile ", StringComparison.Ordinal) || name.StartsWith("WV2Profile", StringComparison.Ordinal))
            {
                yield return Path.Combine(sub, "Cache");
                yield return Path.Combine(sub, "Code Cache");
                yield return Path.Combine(sub, "GPUCache");
            }
            if (name.StartsWith("webcache", StringComparison.OrdinalIgnoreCase))
                yield return sub;
        }
    }
}

public static class LeftoverFinder
{
    public sealed record Leftover(string Path, long Size, DateTime LastChange);
    public static readonly TimeSpan MinIdle = TimeSpan.FromDays(90);
    public const long MinSize = 52_428_800L;

    private static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Windows", "Packages", "Temp", "Programs", "Publishers", "Comms", "ConnectedDevicesPlatform",
        "D3DSCache", "CrashDumps", "IsolatedStorage", "VirtualStore", "PlaceholderTileLogoFolder", "Package Cache",
        "Microsoft Help", "Microsoft_Corporation", "MicrosoftEdge", "History", "Application Data", "NVIDIA",
        "NVIDIA Corporation", "AMD", "ATI", "Intel", "Realtek", "npm", "npm-cache", "pip", "Yarn", "NuGet",
        "pnpm", "pnpm-cache", "node-gyp", "Python", "Java", "Sun", "Oracle", "Adobe", "Google", "Mozilla",
        "BraveSoftware", "Opera Software", "Vivaldi", "Chromium", "Steam", "Discord", "Spotify", "Slack", "Code",
        "Battle.net", "EpicGamesLauncher", "Electronic Arts", "Ubisoft Game Launcher", "Riot Games", "GOG.com",
        "Spacy", "Roomy", "SquirrelTemp", "Downloaded Installations", "ElevatedDiagnostics"
    };

    private static string Norm(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static IReadOnlyList<string> DefaultRoots() => new[] { Env.Local, Env.Roaming, Env.ProgramData };

    public static HashSet<string> InstalledNames()
    {
        var names = new HashSet<string>();
        void AddName(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return;
            string n = Norm(s);
            if (n.Length >= 3) names.Add(n);
            foreach (string part in s.Split(new[] { ' ', '.', '_', '-', '(', ')', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string pn = Norm(part);
                if (pn.Length >= 4) names.Add(pn);
            }
        }

        foreach (var (hive, view) in new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Default)
        })
        {
            try
            {
                using var rk = RegistryKey.OpenBaseKey(hive, view).OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
                if (rk == null) continue;
                foreach (string sub in rk.GetSubKeyNames())
                {
                    AddName(sub);
                    using var sk = rk.OpenSubKey(sub);
                    AddName(sk?.GetValue("DisplayName") as string);
                    AddName(sk?.GetValue("Publisher") as string);
                    if (sk?.GetValue("InstallLocation") is string { Length: > 3 } loc)
                        AddName(Path.GetFileName(loc.TrimEnd('\\')));
                }
            }
            catch
            {
            }
        }

        foreach (string dir in new[] { Env.ProgramFiles, Env.ProgramFilesX86, Env.L("Programs") })
        {
            try
            {
                foreach (string sub in Directory.EnumerateDirectories(dir))
                    AddName(Path.GetFileName(sub));
            }
            catch
            {
            }
        }
        return names;
    }

    public static List<Leftover> Find(IReadOnlyList<string> roots, HashSet<string> installed, DateTime nowUtc, CancellationToken ct)
    {
        var list = new List<Leftover>();
        var cutoff = nowUtc - MinIdle;
        foreach (string root in roots)
        {
            if (!Directory.Exists(root)) continue;
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); }
            catch { continue; }

            foreach (string dir in dirs)
            {
                ct.ThrowIfCancellationRequested();
                string name = Path.GetFileName(dir);
                if (Never.Contains(name)) continue;
                string norm = Norm(name);
                if (norm.Length < 3 || installed.Contains(norm)) continue;

                try
                {
                    var di = new DirectoryInfo(dir);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    DateTime latest = di.LastWriteTimeUtc;
                    if (latest > cutoff) continue;

                    var (bytes, files) = FileOps.Measure(dir, null, ct);
                    if (bytes >= MinSize && files > 0)
                        list.Add(new Leftover(dir, bytes, di.LastWriteTime));
                }
                catch
                {
                }
            }
        }
        return list.OrderByDescending(l => l.Size).ToList();
    }
}
