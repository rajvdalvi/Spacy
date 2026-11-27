using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacy.Core;

public static class Catalog
{
    public static CleanupCategory Create(string id) => id switch
    {
        "recycle" => new CleanupCategory
        {
            Id = id,
            Title = "Recycle Bin",
            Glyph = "\uE74D",
            Description = "Items already waiting in Windows Recycle Bin.",
            Action = CleanAction.EmptyRecycleBin,
            SelectedByDefault = true,
            ShowItems = false
        },
        "temp" => new CleanupCategory
        {
            Id = id,
            Title = "System & User Temp",
            Glyph = "\uE823",
            Description = "Temporary scratch files left by installers and apps older than 24h.",
            SelectedByDefault = true
        },
        "browser" => new CleanupCategory
        {
            Id = id,
            Title = "Browser Caches",
            Glyph = "\uE774",
            Description = "Re-downloadable image, script, and GPU caches (keeps logins & bookmarks).",
            SelectedByDefault = true
        },
        "apps" => new CleanupCategory
        {
            Id = id,
            Title = "App & Launcher Caches",
            Glyph = "\uE71D",
            Description = "Media and webview caches from Discord, Slack, Teams, Spotify & game clients.",
            SelectedByDefault = true
        },
        "devcache" => new CleanupCategory
        {
            Id = id,
            Title = "Developer Tool Caches",
            Glyph = "\uE943",
            Description = "Package caches from npm, pnpm, Yarn, pip, NuGet, Gradle, Cargo & VS Code.",
            SelectedByDefault = false
        },
        "shaders" => new CleanupCategory
        {
            Id = id,
            Title = "GPU & Game Shader Caches",
            Glyph = "\uE790",
            Description = "Compiled DirectX, NVIDIA, AMD, Intel & Steam shaders (rebuilt automatically).",
            SelectedByDefault = false
        },
        "crash" => new CleanupCategory
        {
            Id = id,
            Title = "Crash Dumps & Error Logs",
            Glyph = "\uEBE8",
            Description = "Windows Error Reporting logs and local application minidumps.",
            SelectedByDefault = true
        },
        "windows" => new CleanupCategory
        {
            Id = id,
            Title = "Windows Update & System Cache",
            Glyph = "\uE895",
            Description = "Old Windows Update downloads, Delivery Optimization & system temp.",
            SelectedByDefault = true
        },
        "installers" => new CleanupCategory
        {
            Id = id,
            Title = "Old Installers in Downloads",
            Glyph = "\uE7B8",
            Safety = Safety.Review,
            Description = "Setup packages (.exe, .msi, .msix) downloaded over 7 days ago."
        },
        "downloads" => new CleanupCategory
        {
            Id = id,
            Title = "Large Old Downloads",
            Glyph = "\uE896",
            Safety = Safety.Review,
            Description = "Files over 250 MB in Downloads untouched for 30+ days."
        },
        "games" => new CleanupCategory
        {
            Id = id,
            Title = "Dormant Steam Games",
            Glyph = "\uE7FC",
            Safety = Safety.Review,
            Description = "Steam titles larger than 1 GB unplayed for 60+ days.",
            Action = CleanAction.SteamUninstall
        },
        "winold" => new CleanupCategory
        {
            Id = id,
            Title = "Previous Windows (Windows.old)",
            Glyph = "\uE81C",
            Safety = Safety.Review,
            Description = "Previous OS backup kept after major Windows updates.",
            Action = CleanAction.OpenSettings,
            ShowItems = false
        },
        "leftovers" => new CleanupCategory
        {
            Id = id,
            Title = "Uninstalled App Leftovers",
            Glyph = "\uE8B7",
            Safety = Safety.Review,
            Description = "Orphaned data folders (50+ MB) idle for 90+ days from removed apps."
        },
        "hibernation" => new CleanupCategory
        {
            Id = id,
            Title = "Hibernation File (hiberfil.sys)",
            Glyph = "\uE7E8",
            Safety = Safety.Review,
            Description = "Disabling Windows Hibernate reclaims gigabytes instantly (Sleep keeps working).",
            Action = CleanAction.TurnOffHibernation,
            ShowItems = false
        },
        _ => new CleanupCategory { Id = id, Title = id }
    };
}

public static class Scanner
{
    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);
    private static readonly HashSet<string> InstallerExt = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle" };

    public static readonly IReadOnlyList<ScanStep> Steps = new[]
    {
        new ScanStep("recycle", "Recycle Bin", RecycleBin),
        new ScanStep("temp", "Temp Files", Temp),
        new ScanStep("browser", "Browser Caches", Browsers),
        new ScanStep("apps", "App Caches", Apps),
        new ScanStep("devcache", "Developer Caches", DevCaches),
        new ScanStep("shaders", "Shader Caches", Shaders),
        new ScanStep("crash", "Crash Dumps", Crashes),
        new ScanStep("windows", "Windows Update", WindowsLeftovers),
        new ScanStep("installers", "Old Installers", Installers),
        new ScanStep("downloads", "Large Downloads", BigDownloads),
        new ScanStep("games", "Steam Games", Games),
        new ScanStep("winold", "Windows.old", WindowsOld),
        new ScanStep("hibernation", "Hibernation", HibernationFile),
        new ScanStep("leftovers", "App Leftovers", Leftovers)
    };

    private static readonly (string Name, string UserData)[] Chromium =
    {
        ("Google Chrome", Env.L("Google", "Chrome", "User Data")),
        ("Microsoft Edge", Env.L("Microsoft", "Edge", "User Data")),
        ("Brave", Env.L("BraveSoftware", "Brave-Browser", "User Data")),
        ("Vivaldi", Env.L("Vivaldi", "User Data")),
        ("Chromium", Env.L("Chromium", "User Data"))
    };

    private static CleanupItem? Item(string name, TimeSpan? minAge, CancellationToken ct, IEnumerable<string> paths)
    {
        var existing = paths.Where(FileOps.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (existing.Count == 0) return null;

        long bytes = 0;
        int files = 0;
        foreach (string p in existing)
        {
            var (b, f) = FileOps.Measure(p, minAge, ct);
            bytes += b;
            files += f;
        }
        if (bytes <= 0) return null;

        return new CleanupItem
        {
            Name = name,
            Paths = existing,
            Size = bytes,
            FileCount = files,
            MinAge = minAge,
            Detail = files == 1 ? "1 file" : $"{files:N0} files"
        };
    }

    private static void Add(CleanupCategory c, CleanupItem? i)
    {
        if (i != null) c.Items.Add(i);
    }

    private static CleanupCategory Sorted(CleanupCategory c)
    {
        c.Items.Sort((a, b) => b.Size.CompareTo(a.Size));
        return c;
    }

    private static string[] Subdirs(string dir)
    {
        try { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : Array.Empty<string>(); }
        catch { return Array.Empty<string>(); }
    }

    private static List<string> Running(params (string Proc, string Name)[] apps)
    {
        var names = new List<string>();
        foreach (var (proc, label) in apps)
        {
            try
            {
                var list = Process.GetProcessesByName(proc);
                if (list.Length > 0 && !names.Contains(label)) names.Add(label);
                foreach (var p in list) p.Dispose();
            }
            catch
            {
            }
        }
        return names;
    }

    private static string? RunningNote(List<string> names)
    {
        if (names.Count == 0) return null;
        string joined = names.Count == 1
            ? names[0]
            : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
        return $"Close {joined} for maximum cleanup.";
    }

    private static DateTime Touched(FileInfo f) => f.CreationTime > f.LastWriteTime ? f.CreationTime : f.LastWriteTime;

    private static CleanupCategory RecycleBin(ScanContext c)
    {
        var cat = Catalog.Create("recycle");
        var (size, count) = Native.QueryRecycleBin();
        if (size > 0)
        {
            cat.Items.Add(new CleanupItem
            {
                Name = "Recycle Bin",
                Paths = new[] { "shell:RecycleBinFolder" },
                Size = size,
                FileCount = (int)Math.Min(int.MaxValue, count),
                Detail = count == 1 ? "1 item" : $"{count:N0} items"
            });
        }
        return cat;
    }

    private static CleanupCategory Temp(ScanContext c)
    {
        var cat = Catalog.Create("temp");
        Add(cat, Item("User Temp Folder", OneDay, c.Token, new[] { Env.Temp }));
        return cat;
    }

    private static CleanupCategory Browsers(ScanContext c)
    {
        var cat = Catalog.Create("browser");
        foreach (var (name, userData) in Chromium)
            Add(cat, Item(name, null, c.Token, CacheFinder.ChromiumCachesUnder(userData)));

        Add(cat, Item("Mozilla Firefox", null, c.Token, Subdirs(Env.L("Mozilla", "Firefox", "Profiles")).Select(p => Path.Combine(p, "cache2"))));
        Add(cat, Item("Opera / Opera GX", null, c.Token, new[]
        {
            Env.L("Opera Software", "Opera Stable", "Cache"),
            Env.L("Opera Software", "Opera GX Stable", "Cache")
        }));

        if (cat.Items.Count > 0)
            cat.Note = RunningNote(Running(("chrome", "Chrome"), ("msedge", "Edge"), ("firefox", "Firefox"), ("brave", "Brave"), ("opera", "Opera"), ("vivaldi", "Vivaldi")));

        return Sorted(cat);
    }

    private static CleanupCategory Apps(ScanContext c)
    {
        var cat = Catalog.Create("apps");
        string[] bits = { "Cache", "Code Cache", "GPUCache" };
        IEnumerable<string> Bits(string root) => bits.Select(b => Path.Combine(root, b));

        Add(cat, Item("Discord", null, c.Token, new[] { "discord", "discordptb", "discordcanary" }.SelectMany(d => Bits(Env.R(d)))));
        Add(cat, Item("Slack", null, c.Token, Bits(Env.R("Slack"))));
        Add(cat, Item("Microsoft Teams (Classic)", null, c.Token, Bits(Env.R("Microsoft", "Teams"))));
        Add(cat, Item("Microsoft Teams", null, c.Token, CacheFinder.ChromiumCachesUnder(Env.L("Packages", "MSTeams_8wekyb3d8bbwe", "LocalCache", "Microsoft", "MSTeams", "EBWebView"))));
        Add(cat, Item("Spotify", null, c.Token, Bits(Env.L("Spotify", "Browser")).Append(Env.L("Spotify", "Data")).Append(Env.L("Packages", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", "LocalCache", "Spotify", "Data"))));
        Add(cat, Item("Epic Games Launcher", null, c.Token, Subdirs(Env.L("EpicGamesLauncher", "Saved")).Where(p => Path.GetFileName(p).StartsWith("webcache", StringComparison.OrdinalIgnoreCase))));
        Add(cat, Item("Steam Web Cache", null, c.Token, new[] { Env.L("Steam", "htmlcache") }));
        Add(cat, Item("Battle.net", null, c.Token, CacheFinder.ChromiumCachesUnder(Env.L("Battle.net"))));
        Add(cat, Item("EA app", null, c.Token, CacheFinder.ChromiumCachesUnder(Env.L("Electronic Arts", "EA Desktop"))));
        Add(cat, Item("Ubisoft Connect", null, c.Token, CacheFinder.ChromiumCachesUnder(Env.L("Ubisoft Game Launcher"))));
        Add(cat, Item("Riot Client", null, c.Token, CacheFinder.ChromiumCachesUnder(Env.L("Riot Games", "Riot Client"))));
        Add(cat, Item("GOG Galaxy", null, c.Token, CacheFinder.ChromiumCachesUnder(Env.L("GOG.com", "Galaxy"))));

        if (cat.Items.Count > 0)
            cat.Note = RunningNote(Running(("Discord", "Discord"), ("slack", "Slack"), ("Teams", "Teams"), ("ms-teams", "Teams"), ("Spotify", "Spotify"), ("EpicGamesLauncher", "Epic Games"), ("Battle.net", "Battle.net"), ("EADesktop", "EA app")));

        return Sorted(cat);
    }

    private static CleanupCategory DevCaches(ScanContext c)
    {
        var cat = Catalog.Create("devcache");
        Add(cat, Item("npm Cache", null, c.Token, new[] { Env.L("npm-cache", "_cacache"), Env.R("npm-cache", "_cacache") }));
        Add(cat, Item("Yarn Cache", null, c.Token, new[] { Env.L("Yarn", "Cache") }));
        Add(cat, Item("pnpm Store Cache", null, c.Token, new[] { Env.L("pnpm", "store") }));
        Add(cat, Item("Python pip Cache", null, c.Token, new[] { Env.L("pip", "Cache") }));
        Add(cat, Item("NuGet HTTP & Package Cache", null, c.Token, new[] { Env.L("NuGet", "v3-cache"), Env.L("NuGet", "plugins-cache") }));
        Add(cat, Item("Gradle Wrapper & Cache", null, c.Token, new[] { Env.U(".gradle", "caches") }));
        Add(cat, Item("Rust Cargo Registry Cache", null, c.Token, new[] { Env.U(".cargo", "registry", "cache") }));
        Add(cat, Item("VS Code Cached Extensions & Data", null, c.Token, new[] { Env.R("Code", "Cache"), Env.R("Code", "Code Cache"), Env.R("Code", "CachedData"), Env.R("Code", "CachedExtensionVSIXs") }));
        return Sorted(cat);
    }

    private static CleanupCategory Shaders(ScanContext c)
    {
        var cat = Catalog.Create("shaders");
        Add(cat, Item("DirectX Shader Cache", null, c.Token, new[] { Env.L("D3DSCache") }));
        Add(cat, Item("NVIDIA Shaders", null, c.Token, new[] { Env.L("NVIDIA", "DXCache"), Env.L("NVIDIA", "GLCache"), Env.L("NVIDIA Corporation", "NV_Cache"), Env.PD("NVIDIA Corporation", "NV_Cache") }));
        Add(cat, Item("AMD Shaders", null, c.Token, new[] { Env.L("AMD", "DxCache"), Env.L("AMD", "DxcCache"), Env.L("AMD", "GLCache"), Env.L("AMD", "VkCache") }));
        Add(cat, Item("Intel Shaders", null, c.Token, new[] { Env.L("Intel", "ShaderCache") }));
        Add(cat, Item("Steam Game Shaders", null, c.Token, Steam.Libraries().Select(l => Path.Combine(l, "steamapps", "shadercache"))));
        return Sorted(cat);
    }

    private static CleanupCategory Crashes(ScanContext c)
    {
        var cat = Catalog.Create("crash");
        Add(cat, Item("App Crash Dumps", null, c.Token, new[] { Env.L("CrashDumps") }));
        Add(cat, Item("Windows Error Reports", null, c.Token, new[] { Env.L("Microsoft", "Windows", "WER") }));
        return Sorted(cat);
    }

    private static CleanupCategory WindowsLeftovers(ScanContext c)
    {
        var cat = Catalog.Create("windows");
        if (!c.IsAdmin)
        {
            cat.Blocked = true;
            cat.Note = "Requires administrator privileges to scan & clear Windows Update caches.";
            return cat;
        }
        Add(cat, Item("Downloaded Windows Updates", null, c.Token, new[] { Env.W("SoftwareDistribution", "Download") }));
        Add(cat, Item("Delivery Optimization Cache", null, c.Token, new[] { Env.W("ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache") }));
        Add(cat, Item("Windows Temp", OneDay, c.Token, new[] { Env.W("Temp") }));
        Add(cat, Item("System Crash Dumps & WER", null, c.Token, new[] { Env.W("Minidump"), Env.W("MEMORY.DMP"), Env.PD("Microsoft", "Windows", "WER", "ReportArchive"), Env.PD("Microsoft", "Windows", "WER", "ReportQueue") }));
        return Sorted(cat);
    }

    private static CleanupCategory Installers(ScanContext c)
    {
        var cat = Catalog.Create("installers");
        DateTime cutoff = DateTime.Now.AddDays(-7);
        foreach (FileInfo fi in c.DownloadFiles)
        {
            try
            {
                if (!InstallerExt.Contains(fi.Extension)) continue;
                if (!string.Equals(fi.DirectoryName?.TrimEnd('\\'), Env.Downloads.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                DateTime dt = Touched(fi);
                if (dt > cutoff) continue;
                cat.Items.Add(new CleanupItem
                {
                    Name = fi.Name,
                    Paths = new[] { fi.FullName },
                    Size = fi.Length,
                    FileCount = 1,
                    IsFile = true,
                    Detail = $"Downloaded {Format.Ago(dt)}"
                });
            }
            catch
            {
            }
        }
        return Sorted(cat);
    }

    private static CleanupCategory BigDownloads(ScanContext c)
    {
        var cat = Catalog.Create("downloads");
        DateTime cutoff = DateTime.Now.AddDays(-30);
        foreach (FileInfo fi in c.DownloadFiles)
        {
            try
            {
                if (fi.Length < 262_144_000L || InstallerExt.Contains(fi.Extension)) continue;
                DateTime dt = Touched(fi);
                if (fi.LastAccessTime > dt) dt = fi.LastAccessTime;
                if (dt > cutoff) continue;
                cat.Items.Add(new CleanupItem
                {
                    Name = fi.Name,
                    Paths = new[] { fi.FullName },
                    Size = fi.Length,
                    FileCount = 1,
                    IsFile = true,
                    Detail = $"Untouched for {Format.Ago(dt)}"
                });
            }
            catch
            {
            }
        }
        return Sorted(cat);
    }

    private static CleanupCategory Games(ScanContext c)
    {
        var cat = Catalog.Create("games");
        DateTime cutoff = DateTime.Now.AddDays(-60);
        foreach (SteamGame g in Steam.Games())
        {
            if (g.Size < 1_073_741_824L) continue;
            if (g.LastPlayed.HasValue && g.LastPlayed.Value > cutoff) continue;
            cat.Items.Add(new CleanupItem
            {
                Name = g.Name,
                Paths = new[] { g.InstallPath },
                Size = g.Size,
                AppId = g.AppId,
                Detail = g.LastPlayed.HasValue ? $"Last played {Format.Ago(g.LastPlayed.Value)}" : "Never played"
            });
        }
        return Sorted(cat);
    }

    private static CleanupCategory? Leftovers(ScanContext c)
    {
        var found = LeftoverFinder.Find(LeftoverFinder.DefaultRoots(), LeftoverFinder.InstalledNames(), DateTime.UtcNow, c.Token);
        if (found.Count == 0) return null;
        var cat = Catalog.Create("leftovers");
        foreach (var l in found)
        {
            cat.Items.Add(new CleanupItem
            {
                Name = Path.GetFileName(l.Path),
                Paths = new[] { l.Path },
                Size = l.Size,
                WholeFolder = true,
                Detail = $"In {Path.GetFileName(Path.GetDirectoryName(l.Path))} • updated {Format.Ago(l.LastChange)}"
            });
        }
        return cat;
    }

    private static CleanupCategory? HibernationFile(ScanContext c)
    {
        long size = Hibernation.FileSize();
        if (size <= 0) return null;
        var cat = Catalog.Create("hibernation");
        cat.Items.Add(new CleanupItem
        {
            Name = "hiberfil.sys",
            Paths = new[] { Hibernation.FilePath },
            Size = size
        });
        return cat;
    }

    private static CleanupCategory? WindowsOld(ScanContext c)
    {
        string path = Path.Combine(Env.SystemRoot, "Windows.old");
        if (!Directory.Exists(path)) return null;
        long bytes = FileOps.Measure(path, null, c.Token).Bytes;
        var cat = Catalog.Create("winold");
        cat.Items.Add(new CleanupItem { Name = "Windows.old", Paths = new[] { path }, Size = bytes });
        return cat;
    }
}

public static class Cleaner
{
    public static CleanResult Run(IReadOnlyList<CleanJob> jobs, IProgress<(double Fraction, string Step)>? progress, bool recycleReview = false, CancellationToken ct = default)
    {
        long total = Math.Max(1, jobs.Sum(j => j.Items.Sum(i => i.Size)));
        long done = 0;
        long freed = 0;
        long skipped = 0;
        long recycled = 0;
        int filesDeleted = 0;

        if (recycleReview)
            jobs = jobs.OrderBy(j => j.Category.Action == CleanAction.EmptyRecycleBin ? 0 : 1).ToList();

        foreach (CleanJob job in jobs)
        {
            string stepLabel = $"Cleaning {job.Category.Title.ToLowerInvariant()}...";
            progress?.Report(((double)done / total, stepLabel));

            if (job.Category.Action == CleanAction.EmptyRecycleBin)
            {
                ct.ThrowIfCancellationRequested();
                long est = job.Items.Sum(i => i.Size);
                long before = Native.QueryRecycleBin().Size;
                Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7u);
                long after = Native.QueryRecycleBin().Size;
                long reclaimed = Math.Max(0, before - after);
                freed += reclaimed;
                skipped += Math.Max(0, est - reclaimed);
                done += est;
                continue;
            }

            if (job.Category.Action != CleanAction.Delete) continue;

            bool recycle = recycleReview && job.Category.Safety == Safety.Review;
            foreach (CleanupItem item in job.Items)
            {
                ct.ThrowIfCancellationRequested();
                long itemFreed = 0;
                foreach (string p in item.Paths)
                {
                    try
                    {
                        if (recycle && (item.IsFile || item.WholeFolder))
                        {
                            var rr = FileOps.Recycle(p, item.MinAge);
                            recycled += rr.Freed;
                            filesDeleted += rr.Files;
                            itemFreed += rr.Freed;
                        }
                        else
                        {
                            var dr = FileOps.Delete(p, item.MinAge, ct);
                            freed += dr.Freed;
                            itemFreed += dr.Freed;
                            filesDeleted += dr.Files;
                            if (item.WholeFolder) FileOps.RemoveIfEmpty(p);
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
                skipped += Math.Max(0, item.Size - itemFreed);
                done += item.Size;
                progress?.Report(((double)done / total, stepLabel));
            }
        }

        progress?.Report((1.0, "Cleanup complete"));
        return new CleanResult(freed, skipped, filesDeleted, recycled);
    }
}
