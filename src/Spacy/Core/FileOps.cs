using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Threading;

namespace Spacy.Core;

public static class FileOps
{
    public readonly record struct DeleteResult(long Freed, int Files, int Failed);

    private static readonly string[] Protected = new[]
    {
        Env.SystemRoot,
        Env.Windows,
        Path.Combine(Env.Windows, "System32"),
        Env.UserProfile,
        Path.GetDirectoryName(Env.UserProfile) ?? "",
        Env.ProgramFiles,
        Env.ProgramFilesX86,
        Env.ProgramData,
        Env.Local,
        Env.Roaming,
        Env.Downloads,
        Env.Documents,
        Env.Desktop,
        Env.Pictures,
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
    }.Where(s => s.Length > 0).Select(Norm).ToArray();

    private static EnumerationOptions Deep() => new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    private static bool IsRuntimeCache(ref FileSystemEntry x) =>
        x.IsDirectory && x.FileName.Equals(".net", StringComparison.OrdinalIgnoreCase);

    private static DateTime Cutoff(TimeSpan? minAge) =>
        minAge.HasValue ? DateTime.UtcNow - minAge.Value : DateTime.MaxValue;

    public static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

    public static (long Bytes, int Files) Measure(string path, TimeSpan? minAge, CancellationToken ct = default)
    {
        long bytes = 0;
        int files = 0;
        DateTime cutoff = Cutoff(minAge);
        try
        {
            string? trusted = SafeFs.TrustedPath(path);
            if (trusted == null) return (0, 0);
            if (File.Exists(trusted))
            {
                var fi = new FileInfo(trusted);
                return fi.LastWriteTimeUtc <= cutoff ? (fi.Length, 1) : (0, 0);
            }
            if (!Directory.Exists(trusted)) return (0, 0);

            foreach (var (len, mod) in new FileSystemEnumerable<(long Len, DateTime Mod)>(
                trusted,
                (ref FileSystemEntry x) => (x.Length, x.LastWriteTimeUtc.UtcDateTime),
                Deep())
            {
                ShouldIncludePredicate = (ref FileSystemEntry x) => !x.IsDirectory,
                ShouldRecursePredicate = (ref FileSystemEntry x) => !IsRuntimeCache(ref x)
            })
            {
                ct.ThrowIfCancellationRequested();
                if (mod <= cutoff)
                {
                    bytes += len;
                    files++;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
        }
        return (bytes, files);
    }

    public static DeleteResult Delete(string path, TimeSpan? minAge, CancellationToken ct = default)
    {
        DateTime cutoff = Cutoff(minAge);
        string? trusted = SafeFs.TrustedPath(path);
        if (trusted == null) return default;
        Guard(path);
        Guard(trusted);

        if (File.Exists(trusted))
        {
            var fi = new FileInfo(trusted);
            if (fi.LastWriteTimeUtc > cutoff) return default;
            long len = fi.Length;
            return SafeFs.Delete(trusted, trusted) ? new DeleteResult(len, 1, 0) : new DeleteResult(0, 0, 1);
        }
        if (!Directory.Exists(trusted)) return default;

        List<(string Path, long Len, DateTime Mod)> entries;
        try
        {
            entries = new FileSystemEnumerable<(string, long, DateTime)>(
                trusted,
                (ref FileSystemEntry x) => (x.ToFullPath(), x.Length, x.LastWriteTimeUtc.UtcDateTime),
                Deep())
            {
                ShouldIncludePredicate = (ref FileSystemEntry x) => !x.IsDirectory,
                ShouldRecursePredicate = (ref FileSystemEntry x) => !IsRuntimeCache(ref x)
            }.ToList();
        }
        catch
        {
            return default;
        }

        long freed = 0;
        int deleted = 0;
        int failed = 0;
        foreach (var (p, len, mod) in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (mod > cutoff) continue;
            if (SafeFs.Delete(p, trusted))
            {
                freed += len;
                deleted++;
            }
            else
            {
                failed++;
            }
        }

        try
        {
            var dirs = new FileSystemEnumerable<string>(
                trusted,
                (ref FileSystemEntry x) => x.ToFullPath(),
                Deep())
            {
                ShouldIncludePredicate = (ref FileSystemEntry x) => x.IsDirectory && !IsRuntimeCache(ref x),
                ShouldRecursePredicate = (ref FileSystemEntry x) => !IsRuntimeCache(ref x)
            }.OrderByDescending(d => d.Count(ch => ch == '\\')).ToList();

            foreach (string d in dirs)
            {
                SafeFs.Delete(d, trusted);
            }
        }
        catch
        {
        }

        return new DeleteResult(freed, deleted, failed);
    }

    public static void RemoveIfEmpty(string path)
    {
        string? trusted = SafeFs.TrustedPath(path);
        if (trusted == null || !Directory.Exists(trusted)) return;
        try
        {
            Guard(trusted);
            SafeFs.Delete(trusted, trusted);
        }
        catch
        {
        }
    }

    public static DeleteResult Recycle(string path, TimeSpan? minAge = null)
    {
        string? trusted = SafeFs.TrustedPath(path);
        if (trusted == null) return default;

        if (Directory.Exists(trusted))
        {
            Guard(path);
            Guard(trusted);
            var (freed, files) = Measure(trusted, null);
            return !Native.SendToRecycleBin(trusted) || Directory.Exists(trusted)
                ? new DeleteResult(0, 0, 1)
                : new DeleteResult(freed, files, 0);
        }
        if (!File.Exists(trusted)) return default;
        Guard(path);
        Guard(trusted);
        var fi = new FileInfo(trusted);
        if (fi.LastWriteTimeUtc > Cutoff(minAge)) return default;
        long len = fi.Length;
        return !Native.SendToRecycleBin(trusted) || File.Exists(trusted)
            ? new DeleteResult(0, 0, 1)
            : new DeleteResult(len, 1, 0);
    }

    private static string Norm(string p)
    {
        try { return Path.GetFullPath(p).TrimEnd('\\'); }
        catch { return p.TrimEnd('\\'); }
    }

    private static void Guard(string path)
    {
        string n = Norm(path);
        if (n.Length <= 3 || Protected.Any(p => string.Equals(p, n, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Refusing to clean a protected location: " + path);
    }
}
