using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Net;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Spacy.Core;

public sealed class SpaceScanner
{
    private const int BigCount = 45;
    private long _files;
    private long _bytes;
    private long _bigFloor = 52_428_800L;
    private readonly object _gate = new();
    private readonly List<BigFile> _big = new();

    private static readonly EnumerationOptions Flat = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    public long Files => Interlocked.Read(in _files);
    public long Bytes => Interlocked.Read(in _bytes);

    public IReadOnlyList<BigFile> BigFiles
    {
        get
        {
            lock (_gate)
                return _big.OrderByDescending(b => b.Size).Take(BigCount).ToList();
        }
    }

    public SpaceNode Scan(string root, CancellationToken ct = default)
    {
        var node = new SpaceNode { Name = root, FullPath = root };
        ScanNode(node, 0, ct);
        return node;
    }

    private void ScanNode(SpaceNode node, int depth, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var subdirs = new List<SpaceNode>();
        long fileBytes = 0;
        int fileCount = 0;

        try
        {
            foreach (var (name, isDir, len) in new FileSystemEnumerable<(string Name, bool Dir, long Len)>(
                node.FullPath,
                (ref FileSystemEntry x) => (x.FileName.ToString(), x.IsDirectory, x.IsDirectory ? 0 : x.Length),
                Flat))
            {
                if (isDir)
                {
                    subdirs.Add(new SpaceNode { Name = name, FullPath = Path.Combine(node.FullPath, name), Parent = node });
                }
                else
                {
                    fileBytes += len;
                    fileCount++;
                    if (len > Interlocked.Read(in _bigFloor))
                        Track(Path.Combine(node.FullPath, name), len);
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is SecurityException)
        {
        }

        node.FileBytes = fileBytes;
        node.FileCount = fileCount;
        Interlocked.Add(ref _files, fileCount);
        Interlocked.Add(ref _bytes, fileBytes);

        if (depth < 3 && subdirs.Count > 1)
        {
            Parallel.ForEach(subdirs, new ParallelOptions { CancellationToken = ct }, d => ScanNode(d, depth + 1, ct));
        }
        else
        {
            foreach (var d in subdirs) ScanNode(d, depth + 1, ct);
        }

        subdirs.Sort((a, b) => b.Size.CompareTo(a.Size));
        node.Children = subdirs;
        node.Size = fileBytes + subdirs.Sum(d => d.Size);
    }

    private void Track(string path, long len)
    {
        lock (_gate)
        {
            _big.Add(new BigFile(path, len));
            if (_big.Count >= 160)
            {
                _big.Sort((a, b) => b.Size.CompareTo(a.Size));
                _big.RemoveRange(BigCount, _big.Count - BigCount);
                Interlocked.Exchange(ref _bigFloor, _big[^1].Size);
            }
        }
    }
}

public static class SpaceReport
{
    public static string BuildText(SpaceNode root, string driveRoot, IEnumerable<BigFile> bigFiles, long total, long free, DateTime generatedAt)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Spacy Storage Map Report · {driveRoot}");
        sb.AppendLine($"Generated: {generatedAt:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Capacity: {Format.Bytes(total)} | Used: {Format.Bytes(total - free)} | Free: {Format.Bytes(free)}");
        sb.AppendLine(new string('=', 72));
        sb.AppendLine();
        sb.AppendLine("TOP FOLDERS");
        foreach (var child in root.Children.OrderByDescending(c => c.Size).Take(30))
        {
            double pct = root.Size > 0 ? child.Size * 100.0 / root.Size : 0;
            sb.AppendLine($"  {Format.Bytes(child.Size),12} ({pct,5:0.0}%)  {child.FullPath}");
        }
        sb.AppendLine();
        sb.AppendLine("BIGGEST FILES");
        foreach (var bf in bigFiles.Take(40))
        {
            sb.AppendLine($"  {Format.Bytes(bf.Size),12}  {bf.Path}");
        }
        return sb.ToString();
    }

    public static string BuildHtml(SpaceNode root, string driveRoot, IEnumerable<BigFile> bigFiles, long total, long free, DateTime generatedAt)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Spacy Space Report</title>");
        sb.AppendLine("<style>body{background:#070B14;color:#F8FAFC;font-family:'Segoe UI',sans-serif;max-width:980px;margin:32px auto;padding:0 20px}");
        sb.AppendLine(".card{background:#0F172A;border:1px solid #1E293B;border-radius:16px;padding:20px;margin-bottom:20px}");
        sb.AppendLine("h1{color:#38BDF8;margin:0 0 6px} table{width:100%;border-collapse:collapse} th,td{text-align:left;padding:8px 10px;border-bottom:1px solid #1E293B} th{color:#94A3B8;font-size:12px}</style></head><body>");
        sb.AppendLine($"<div class=\"card\"><h1>Spacy Space Report &middot; {WebUtility.HtmlEncode(driveRoot)}</h1>");
        sb.AppendLine($"<p>Generated {generatedAt:yyyy-MM-dd HH:mm} &bull; Capacity {Format.Bytes(total)} &bull; Free {Format.Bytes(free)}</p></div>");
        sb.AppendLine("<div class=\"card\"><h2>Top Folders</h2><table><tr><th>Folder</th><th>Size</th><th>Share</th></tr>");
        foreach (var child in root.Children.OrderByDescending(c => c.Size).Take(30))
        {
            double pct = root.Size > 0 ? child.Size * 100.0 / root.Size : 0;
            sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(child.FullPath)}</td><td>{Format.Bytes(child.Size)}</td><td>{pct:0.0}%</td></tr>");
        }
        sb.AppendLine("</table></div><div class=\"card\"><h2>Biggest Files</h2><table><tr><th>Path</th><th>Size</th></tr>");
        foreach (var bf in bigFiles.Take(40))
        {
            sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(bf.Path)}</td><td>{Format.Bytes(bf.Size)}</td></tr>");
        }
        sb.AppendLine("</table></div></body></html>");
        return sb.ToString();
    }
}
