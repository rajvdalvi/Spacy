using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Spacy.Core;

public static class DiskEngineService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".ts" };
    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".heic", ".svg", ".raw", ".cr2", ".nef", ".psd", ".tiff" };
    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".flac", ".wav", ".aac", ".ogg", ".m4a", ".wma", ".opus" };
    private static readonly HashSet<string> ArchiveExts = new(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".rar", ".7z", ".tar", ".gz", ".xz", ".iso", ".img", ".exe", ".msi", ".msix", ".cab" };
    private static readonly HashSet<string> DocExts = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".csv", ".json", ".xml" };
    private static readonly HashSet<string> DevExts = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".rs", ".ts", ".tsx", ".js", ".jsx", ".py", ".cpp", ".c", ".h", ".dll", ".lib", ".pdb", ".wasm", ".obj" };

    public static string Classify(string ext)
    {
        if (VideoExts.Contains(ext)) return "video";
        if (ImageExts.Contains(ext)) return "image";
        if (AudioExts.Contains(ext)) return "audio";
        if (ArchiveExts.Contains(ext)) return "archive";
        if (DocExts.Contains(ext)) return "docs";
        if (DevExts.Contains(ext)) return "dev";
        return "other";
    }

    public static List<DriveOverview> GetDrives()
    {
        var list = new List<DriveOverview>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.TotalSize <= 0) continue;
                long used = d.TotalSize - d.AvailableFreeSpace;
                list.Add(new DriveOverview
                {
                    Path = d.RootDirectory.FullName,
                    Name = d.Name.TrimEnd('\\'),
                    Label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel,
                    DriveType = d.DriveType.ToString(),
                    TotalBytes = d.TotalSize,
                    FreeBytes = d.AvailableFreeSpace,
                    UsedBytes = used,
                    UsedPercent = Math.Round(used * 100.0 / d.TotalSize, 1)
                });
            }
            catch { }
        }
        return list;
    }

    public static List<QuickPlace> GetPlaces()
    {
        var places = new List<QuickPlace>();
        void Add(string name, Environment.SpecialFolder sf, string kind)
        {
            var p = Environment.GetFolderPath(sf);
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                places.Add(new QuickPlace { Name = name, Path = p, Kind = kind });
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (Directory.Exists(home)) places.Add(new QuickPlace { Name = "Home", Path = home, Kind = "home" });
        var dl = Path.Combine(home, "Downloads");
        if (Directory.Exists(dl)) places.Add(new QuickPlace { Name = "Downloads", Path = dl, Kind = "downloads" });
        Add("Desktop", Environment.SpecialFolder.DesktopDirectory, "desktop");
        Add("Documents", Environment.SpecialFolder.MyDocuments, "docs");
        Add("Pictures", Environment.SpecialFolder.MyPictures, "images");
        return places;
    }

    public static Task<ScanResultDto> ScanAsync(string rootPath, SpacySettings settings,
        Action<int, long, string> onProgress, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var excluded = new HashSet<string>(settings.ExcludedFolders, StringComparer.OrdinalIgnoreCase);

            // Lock-free category accumulators (fixed order matching Classify keys)
            string[] catKeys = ["video", "image", "audio", "archive", "dev", "docs", "other"];
            string[] catLabels = ["Videos", "Images", "Audio", "Archives & Apps", "Developer & Code", "Documents", "Other Files"];
            long[] catBytes = new long[7];
            int[] catCounts = new int[7];
            var catTops = new List<FileItemDto>[7];
            var catLocks = new object[7];
            var catFloors = new long[7];
            for (int i = 0; i < 7; i++) { catTops[i] = new List<FileItemDto>(46); catLocks[i] = new object(); }

            int CatIndex(string ext) => Classify(ext) switch
            {
                "video" => 0, "image" => 1, "audio" => 2, "archive" => 3, "dev" => 4, "docs" => 5, _ => 6
            };

            var largeLock = new object();
            var largeList = new List<FileItemDto>(82);
            long largeFloor = 0;

            int totalFiles = 0, totalFolders = 0, unreadable = 0;
            long totalBytes = 0;
            long lastReportMs = 0;
            int maxPar = Math.Max(4, Environment.ProcessorCount * 2);

            var enumOpts = new EnumerationOptions
            {
                RecurseSubdirectories = false,
                IgnoreInaccessible = true,
                ReturnSpecialDirectories = false,
                AttributesToSkip = settings.OneFileSystem ? FileAttributes.ReparsePoint : 0
            };

            FileItemDto ScanDir(string dirPath, int depth)
            {
                ct.ThrowIfCancellationRequested();
                Interlocked.Increment(ref totalFolders);

                var name = Path.GetFileName(dirPath.TrimEnd('\\', '/'));
                var node = new FileItemDto
                {
                    Name = string.IsNullOrEmpty(name) ? dirPath : name,
                    Path = dirPath,
                    IsDir = true,
                    ModifiedMs = 0
                };

                if (excluded.Contains(dirPath.TrimEnd('\\')) || (name.Length > 0 && excluded.Contains(name)))
                    return node;

                long dirBytes = 0;
                int dirFileCount = 0;
                var subDirs = new List<string>();
                var children = depth <= 4 ? new List<FileItemDto>() : null;

                try
                {
                    var entries = new FileSystemEnumerable<(string Name, bool IsDir, long Size, long ModMs)>(
                        dirPath,
                        static (ref FileSystemEntry e) => (
                            e.FileName.ToString(),
                            e.IsDirectory,
                            e.IsDirectory ? 0L : e.Length,
                            e.LastWriteTimeUtc.ToUnixTimeMilliseconds()
                        ),
                        enumOpts);

                    foreach (var entry in entries)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (entry.IsDir)
                        {
                            if (!excluded.Contains(entry.Name))
                                subDirs.Add(Path.Combine(dirPath, entry.Name));
                            continue;
                        }

                        long sz = entry.Size;
                        dirBytes += sz;
                        dirFileCount++;

                        int ci = CatIndex(Path.GetExtension(entry.Name));
                        Interlocked.Add(ref catBytes[ci], sz);
                        Interlocked.Increment(ref catCounts[ci]);

                        bool wantCat = sz >= Interlocked.Read(ref catFloors[ci]);
                        bool wantLarge = sz >= Interlocked.Read(ref largeFloor);
                        bool wantChild = children != null && (children.Count < 60 || sz >= 1024 * 1024);

                        if (wantCat || wantLarge || wantChild)
                        {
                            var fDto = new FileItemDto
                            {
                                Name = entry.Name,
                                Path = Path.Combine(dirPath, entry.Name),
                                IsDir = false,
                                SizeBytes = sz,
                                FileCount = 1,
                                Category = catKeys[ci],
                                ModifiedMs = entry.ModMs
                            };

                            if (wantCat)
                            {
                                lock (catLocks[ci])
                                {
                                    var top = catTops[ci];
                                    if (top.Count < 45 || sz > top[^1].SizeBytes)
                                    {
                                        top.Add(fDto);
                                        top.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
                                        if (top.Count > 45) top.RemoveAt(top.Count - 1);
                                        if (top.Count == 45) Interlocked.Exchange(ref catFloors[ci], top[^1].SizeBytes);
                                    }
                                }
                            }

                            if (wantLarge)
                            {
                                lock (largeLock)
                                {
                                    if (largeList.Count < 80 || sz > largeList[^1].SizeBytes)
                                    {
                                        largeList.Add(fDto);
                                        largeList.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
                                        if (largeList.Count > 80) largeList.RemoveAt(largeList.Count - 1);
                                        if (largeList.Count == 80) Interlocked.Exchange(ref largeFloor, largeList[^1].SizeBytes);
                                    }
                                }
                            }

                            if (wantChild) children!.Add(fDto);
                        }
                    }
                }
                catch { Interlocked.Increment(ref unreadable); }

                if (dirFileCount > 0)
                {
                    int tf = Interlocked.Add(ref totalFiles, dirFileCount);
                    long tb = Interlocked.Add(ref totalBytes, dirBytes);
                    long nowMs = sw.ElapsedMilliseconds;
                    long prev = Interlocked.Read(ref lastReportMs);
                    if (nowMs - prev > 80 && Interlocked.CompareExchange(ref lastReportMs, nowMs, prev) == prev)
                        onProgress(tf, tb, dirPath);
                }

                if (subDirs.Count > 0)
                {
                    if (depth < 4 && subDirs.Count > 1)
                    {
                        var childBag = children != null ? new ConcurrentBag<FileItemDto>() : null;
                        Parallel.ForEach(
                            subDirs,
                            new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = maxPar },
                            sub =>
                            {
                                var child = ScanDir(sub, depth + 1);
                                Interlocked.Add(ref dirBytes, child.SizeBytes);
                                Interlocked.Add(ref dirFileCount, child.FileCount);
                                if (childBag != null && child.SizeBytes > 0) childBag.Add(child);
                            });
                        if (childBag != null) children!.AddRange(childBag);
                    }
                    else
                    {
                        foreach (var sub in subDirs)
                        {
                            var child = ScanDir(sub, depth + 1);
                            dirBytes += child.SizeBytes;
                            dirFileCount += child.FileCount;
                            if (children != null && child.SizeBytes > 0) children.Add(child);
                        }
                    }
                }

                if (children != null)
                {
                    children.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
                    if (depth > 0 && children.Count > 45)
                        children = children.Take(45).ToList();
                    node.Children = children;
                }

                node.SizeBytes = dirBytes;
                node.FileCount = dirFileCount;
                return node;
            }

            var rootNode = ScanDir(rootPath, 0);
            onProgress(totalFiles, totalBytes, rootPath);

            var categories = new List<CategoryStatDto>(7);
            for (int i = 0; i < 7; i++)
            {
                categories.Add(new CategoryStatDto
                {
                    Key = catKeys[i],
                    Label = catLabels[i],
                    Bytes = catBytes[i],
                    Count = catCounts[i],
                    TopFiles = catTops[i]
                });
            }

            return new ScanResultDto
            {
                RootPath = rootPath,
                TotalBytes = totalBytes,
                TotalFiles = totalFiles,
                TotalFolders = totalFolders,
                UnreadableCount = unreadable,
                ElapsedMs = sw.ElapsedMilliseconds,
                RootNode = rootNode,
                Categories = categories.OrderByDescending(c => c.Bytes).ToList(),
                LargestFiles = largeList
            };
        }, ct);
    }

    public static Task<List<DuplicateGroupDto>> FindDuplicatesAsync(string rootPath, SpacySettings settings,
        Action<string, int> onProgress, CancellationToken ct)
    {
        return Task.Run(async () =>
        {
            long minBytes = Math.Max(1024, (long)(settings.MinDuplicateMb * 1024 * 1024));
            var bySize = new Dictionary<long, List<FileInfo>>();
            var enumOpts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = settings.OneFileSystem ? FileAttributes.ReparsePoint : 0
            };

            onProgress("Indexing file sizes", 10);
            try
            {
                foreach (var fi in new DirectoryInfo(rootPath).EnumerateFiles("*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    if (fi.Length < minBytes) continue;
                    if (!bySize.TryGetValue(fi.Length, out var lst)) { lst = []; bySize[fi.Length] = lst; }
                    lst.Add(fi);
                }
            }
            catch { }

            var sizeCollisions = bySize.Where(kv => kv.Value.Count > 1).ToList();
            onProgress($"Fingerprinting {sizeCollisions.Count} size groups", 40);

            var partialGroups = new ConcurrentDictionary<(long Size, string Partial), ConcurrentBag<FileInfo>>();
            await Parallel.ForEachAsync(sizeCollisions.SelectMany(x => x.Value),
                new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8), CancellationToken = ct },
                async (fi, token) =>
                {
                    string partHash = await ComputePartialHashAsync(fi.FullName, fi.Length, token);
                    if (!string.IsNullOrEmpty(partHash))
                        partialGroups.GetOrAdd((fi.Length, partHash), _ => []).Add(fi);
                });

            var fullCandidates = partialGroups.Where(kv => kv.Value.Count > 1).ToList();
            onProgress($"Verifying {fullCandidates.Count} SHA-256 matches", 75);

            var exactGroups = new ConcurrentDictionary<string, ConcurrentBag<FileInfo>>();
            await Parallel.ForEachAsync(fullCandidates.SelectMany(x => x.Value),
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                async (fi, token) =>
                {
                    string fullHash = await ComputeFullHashAsync(fi.FullName, token);
                    if (!string.IsNullOrEmpty(fullHash))
                        exactGroups.GetOrAdd($"{fi.Length}:{fullHash}", _ => []).Add(fi);
                });

            onProgress("Finalizing duplicates", 100);
            return exactGroups
                .Where(kv => kv.Value.Count > 1)
                .Select(kv =>
                {
                    var items = kv.Value.OrderByDescending(f => f.LastWriteTimeUtc).ToList();
                    long sz = items[0].Length;
                    return new DuplicateGroupDto
                    {
                        Hash = kv.Key.Split(':')[1][..12],
                        SizeEach = sz,
                        WastedBytes = sz * (items.Count - 1),
                        Files = items.Select(f => new DuplicateFileDto
                        {
                            Name = f.Name,
                            Path = f.FullName,
                            Directory = f.DirectoryName ?? "",
                            ModifiedMs = new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds()
                        }).ToList()
                    };
                })
                .OrderByDescending(g => g.WastedBytes)
                .Take(120)
                .ToList();
        }, ct);
    }

    private static async Task<string> ComputePartialHashAsync(string path, long len, CancellationToken ct)
    {
        try
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 8192, true);
            byte[] buf = new byte[Math.Min(12288, (int)Math.Min(int.MaxValue, len))];
            int read = await fs.ReadAsync(buf.AsMemory(0, Math.Min(8192, buf.Length)), ct);
            if (len > 12288)
            {
                fs.Seek(-4096, SeekOrigin.End);
                read += await fs.ReadAsync(buf.AsMemory(8192, 4096), ct);
            }
            return Convert.ToHexString(SHA256.HashData(buf.AsSpan(0, read)));
        }
        catch { return ""; }
    }

    private static async Task<string> ComputeFullHashAsync(string path, CancellationToken ct)
    {
        try
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, true);
            return Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
        }
        catch { return ""; }
    }

    public static Task<List<JunkBucketDto>> ScanJunkAsync()
    {
        return Task.Run(() =>
        {
            var list = new List<JunkBucketDto>();
            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            (long Bytes, long Count) MeasureDir(string path, string pattern = "*")
            {
                if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return (0, 0);
                long bytes = 0, count = 0;
                try
                {
                    foreach (var f in new DirectoryInfo(path).EnumerateFiles(pattern, new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true }))
                    {
                        bytes += f.Length;
                        count++;
                    }
                }
                catch { }
                return (bytes, count);
            }

            // 1. User Temp
            var tempPath = Path.GetTempPath();
            var (tb, tc) = MeasureDir(tempPath);
            list.Add(new JunkBucketDto { Key = "user_temp", Title = "Temporary App Files", Subtitle = tempPath, Path = tempPath, Bytes = tb, FileCount = tc, SafeAutoClean = true });

            // 2. Crash Dumps
            var dumps = Path.Combine(localApp, "CrashDumps");
            var (db, dc) = MeasureDir(dumps);
            list.Add(new JunkBucketDto { Key = "crash_dumps", Title = "Application Crash Dumps", Subtitle = dumps, Path = dumps, Bytes = db, FileCount = dc, SafeAutoClean = true });

            // 3. Windows Explorer Thumbnails
            var thumbDir = Path.Combine(localApp, "Microsoft", "Windows", "Explorer");
            var (thb, thc) = MeasureDir(thumbDir, "thumbcache_*.db");
            list.Add(new JunkBucketDto { Key = "thumbs", Title = "Explorer Thumbnail Cache", Subtitle = thumbDir, Path = thumbDir, Bytes = thb, FileCount = thc, SafeAutoClean = true });

            // 4. Edge Cache
            var edgeCache = Path.Combine(localApp, "Microsoft", "Edge", "User Data", "Default", "Cache", "Cache_Data");
            var (eb, ec) = MeasureDir(edgeCache);
            list.Add(new JunkBucketDto { Key = "edge_cache", Title = "Microsoft Edge Cache", Subtitle = edgeCache, Path = edgeCache, Bytes = eb, FileCount = ec, SafeAutoClean = true });

            // 5. Chrome Cache
            var chromeCache = Path.Combine(localApp, "Google", "Chrome", "User Data", "Default", "Cache", "Cache_Data");
            var (cb, cc) = MeasureDir(chromeCache);
            list.Add(new JunkBucketDto { Key = "chrome_cache", Title = "Google Chrome Cache", Subtitle = chromeCache, Path = chromeCache, Bytes = cb, FileCount = cc, SafeAutoClean = true });

            // 6. Recycle Bin
            var rb = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            try { SHQueryRecycleBinW(null, ref rb); } catch { }
            list.Add(new JunkBucketDto { Key = "recycle_bin", Title = "Windows Recycle Bin", Subtitle = "Deleted files awaiting permanent cleanup", Path = "shell:RecycleBinFolder", Bytes = Math.Max(0, rb.i64Size), FileCount = Math.Max(0, rb.i64NumItems), SafeAutoClean = true });

            return list;
        });
    }

    public static Task<(int Deleted, long FreedBytes)> CleanJunkBucketAsync(string key)
    {
        return Task.Run(() =>
        {
            if (key == "recycle_bin")
            {
                var rb = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
                try { SHQueryRecycleBinW(null, ref rb); } catch { }
                try { SHEmptyRecycleBinW(IntPtr.Zero, null, 0x07 /* NOCONFIRMATION | NOPROGRESSUI | NOSOUND */); } catch { }
                return ((int)Math.Max(0, rb.i64NumItems), Math.Max(0, rb.i64Size));
            }

            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string target = key switch
            {
                "user_temp" => Path.GetTempPath(),
                "crash_dumps" => Path.Combine(localApp, "CrashDumps"),
                "thumbs" => Path.Combine(localApp, "Microsoft", "Windows", "Explorer"),
                "edge_cache" => Path.Combine(localApp, "Microsoft", "Edge", "User Data", "Default", "Cache", "Cache_Data"),
                "chrome_cache" => Path.Combine(localApp, "Google", "Chrome", "User Data", "Default", "Cache", "Cache_Data"),
                _ => ""
            };
            if (string.IsNullOrWhiteSpace(target) || !Directory.Exists(target)) return (0, 0L);

            string pattern = key == "thumbs" ? "thumbcache_*.db" : "*";
            int count = 0; long freed = 0;
            foreach (var f in new DirectoryInfo(target).EnumerateFiles(pattern, new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true }))
            {
                try { long sz = f.Length; f.Delete(); count++; freed += sz; } catch { }
            }
            if (key == "user_temp")
            {
                foreach (var d in new DirectoryInfo(target).EnumerateDirectories())
                {
                    try { if (!d.EnumerateFileSystemInfos().Any()) d.Delete(); } catch { }
                }
            }
            return (count, freed);
        });
    }

    public static Task<(int MovedCount, long FreedBytes)> MoveToRecycleBinAsync(IReadOnlyList<string> paths, Action<int, int> onProgress, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            int moved = 0; long freed = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                string p = paths[i];
                long sz = 0;
                try { if (File.Exists(p)) sz = new FileInfo(p).Length; } catch { }

                var op = new SHFILEOPSTRUCT
                {
                    wFunc = 3 /* FO_DELETE */,
                    pFrom = p + "\0\0",
                    fFlags = 0x0040 /* FOF_ALLOWUNDO */ | 0x0010 /* FOF_NOCONFIRMATION */ | 0x0004 /* FOF_SILENT */ | 0x0400 /* FOF_NOERRORUI */
                };
                if (SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted)
                {
                    moved++;
                    freed += sz;
                }
                onProgress(i + 1, paths.Count);
            }
            return (moved, freed);
        }, ct);
    }

    public static void RevealInExplorer(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch { }
    }

    public static void OpenItem(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    // Roomy-inspired power extras: Steam Games Inspector & Hibernation file size
    public static object GetSystemInsights()
    {
        var games = new List<object>();
        try
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string sp && Directory.Exists(sp))
                roots.Add(Path.GetFullPath(sp.Replace('/', '\\')).TrimEnd('\\'));
            var pf86 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            if (Directory.Exists(pf86)) roots.Add(pf86.TrimEnd('\\'));

            var allLibs = new HashSet<string>(roots, StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots)
            {
                var vdf = Path.Combine(r, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        var p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(p)) allLibs.Add(Path.GetFullPath(p).TrimEnd('\\'));
                    }
                }
            }

            foreach (var lib in allLibs)
            {
                var sa = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(sa)) continue;
                foreach (var acf in Directory.EnumerateFiles(sa, "appmanifest_*.acf"))
                {
                    try
                    {
                        var txt = File.ReadAllText(acf);
                        string? Val(string k)
                        {
                            var mm = Regex.Match(txt, "\"" + k + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
                            return mm.Success ? mm.Groups[1].Value : null;
                        }
                        var id = Val("appid");
                        var name = Val("name");
                        var dir = Val("installdir");
                        if (id == null || name == null || dir == null || id == "228980") continue;
                        long.TryParse(Val("SizeOnDisk"), out long sz);
                        games.Add(new { appId = id, name, sizeBytes = sz, path = Path.Combine(sa, "common", dir) });
                    }
                    catch { }
                }
            }
        }
        catch { }

        long hiberBytes = 0;
        try
        {
            var h = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "hiberfil.sys");
            if (File.Exists(h)) hiberBytes = new FileInfo(h).Length;
        }
        catch { }

        return new
        {
            hibernationBytes = hiberBytes,
            steamGames = games
        };
    }
}
