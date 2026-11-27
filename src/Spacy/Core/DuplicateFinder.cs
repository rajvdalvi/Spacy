using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace Spacy.Core;

public static class DuplicateFinder
{
    public const long DefaultMinBytes = 65_536L; // Skip tiny <64 KB files for fast meaningful deduplication

    public static List<DuplicateGroup> Scan(
        string rootPath,
        long minBytes,
        IProgress<(int FilesScanned, string Stage)>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
            return new List<DuplicateGroup>();

        progress?.Report((0, "Indexing files by size..."));

        var sizeBuckets = new Dictionary<long, List<DuplicateFileEntry>>();
        int scanned = 0;

        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
            ReturnSpecialDirectories = false
        };

        foreach (var entry in new FileSystemEnumerable<DuplicateFileEntry>(
            rootPath,
            (ref FileSystemEntry x) =>
            {
                string full = x.ToFullPath();
                return new DuplicateFileEntry(full, Path.GetDirectoryName(full) ?? "", x.FileName.ToString(), x.Length, x.LastWriteTimeUtc.LocalDateTime);
            },
            opts)
        {
            ShouldIncludePredicate = (ref FileSystemEntry x) => !x.IsDirectory && x.Length >= minBytes,
            ShouldRecursePredicate = (ref FileSystemEntry x) =>
                !x.FileName.Equals("Windows", StringComparison.OrdinalIgnoreCase) &&
                !x.FileName.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) &&
                !x.FileName.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
        })
        {
            ct.ThrowIfCancellationRequested();
            if (!sizeBuckets.TryGetValue(entry.Size, out var bucket))
            {
                bucket = new List<DuplicateFileEntry>();
                sizeBuckets[entry.Size] = bucket;
            }
            bucket.Add(entry);
            scanned++;
            if (scanned % 500 == 0) progress?.Report((scanned, "Indexing files by size..."));
        }

        var candidateBuckets = sizeBuckets.Values.Where(b => b.Count > 1).ToList();
        progress?.Report((scanned, $"Fingerprinting {candidateBuckets.Count:N0} size matches..."));

        var quickBuckets = new Dictionary<string, List<DuplicateFileEntry>>();
        foreach (var bucket in candidateBuckets)
        {
            foreach (var file in bucket)
            {
                ct.ThrowIfCancellationRequested();
                string? qh = QuickHash(file.FullPath, file.Size);
                if (qh == null) continue;
                string key = $"{file.Size}:{qh}";
                if (!quickBuckets.TryGetValue(key, out var list))
                {
                    list = new List<DuplicateFileEntry>();
                    quickBuckets[key] = list;
                }
                list.Add(file);
            }
        }

        var finalBuckets = quickBuckets.Values.Where(b => b.Count > 1).ToList();
        progress?.Report((scanned, $"Verifying SHA-256 across {finalBuckets.Count:N0} candidate groups..."));

        var result = new List<DuplicateGroup>();
        foreach (var bucket in finalBuckets)
        {
            var exactGroups = new Dictionary<string, List<DuplicateFileEntry>>();
            foreach (var file in bucket)
            {
                ct.ThrowIfCancellationRequested();
                string? fullHash = FullHash(file.FullPath);
                if (fullHash == null) continue;
                if (!exactGroups.TryGetValue(fullHash, out var list))
                {
                    list = new List<DuplicateFileEntry>();
                    exactGroups[fullHash] = list;
                }
                list.Add(file);
            }

            foreach (var kv in exactGroups)
            {
                if (kv.Value.Count > 1)
                {
                    result.Add(new DuplicateGroup
                    {
                        Hash = kv.Key,
                        FileSize = kv.Value[0].Size,
                        Files = kv.Value.OrderBy(f => f.LastWriteTime).ToList()
                    });
                }
            }
        }

        return result.OrderByDescending(g => g.WastedBytes).ToList();
    }

    private static string? QuickHash(string path, long size)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
            using var sha = SHA256.Create();
            byte[] buf = new byte[Math.Min(65536, size)];
            int readHead = fs.Read(buf, 0, buf.Length);
            sha.TransformBlock(buf, 0, readHead, null, 0);

            if (size > 65536 * 2)
            {
                fs.Seek(-65536, SeekOrigin.End);
                int readTail = fs.Read(buf, 0, 65536);
                sha.TransformBlock(buf, 0, readTail, null, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return Convert.ToHexString(sha.Hash!);
        }
        catch
        {
            return null;
        }
    }

    private static string? FullHash(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 131072);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(fs));
        }
        catch
        {
            return null;
        }
    }
}
