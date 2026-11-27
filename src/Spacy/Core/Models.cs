using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacy.Core;

public enum Safety
{
    Safe,
    Review
}

public enum CleanAction
{
    Delete,
    EmptyRecycleBin,
    OpenSettings,
    SteamUninstall,
    TurnOffHibernation
}

public enum SpacyThemeId
{
    WindowsSystem,
    FluentBlue,
    SlateTeal,
    GraphiteCopper
}

public sealed class CleanupItem
{
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public IReadOnlyList<string> Paths { get; init; } = Array.Empty<string>();
    public long Size { get; init; }
    public int FileCount { get; init; }
    public bool IsFile { get; init; }
    public bool WholeFolder { get; init; }
    public TimeSpan? MinAge { get; init; }
    public string? AppId { get; init; }
}

public sealed class CleanupCategory
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Glyph { get; init; } = "\uE74D";
    public Safety Safety { get; init; } = Safety.Safe;
    public CleanAction Action { get; init; } = CleanAction.Delete;
    public bool SelectedByDefault { get; init; }
    public bool ShowItems { get; init; } = true;
    public bool Blocked { get; set; }
    public string? Note { get; set; }
    public List<CleanupItem> Items { get; } = new();
    public long Size => Items.Sum(i => i.Size);
}

public sealed record CleanJob(CleanupCategory Category, IReadOnlyList<CleanupItem> Items);

public sealed record CleanResult(long Freed, long Skipped, int FilesDeleted, long Recycled);

public sealed class ScanContext
{
    public bool IsAdmin { get; init; }
    public CancellationToken Token { get; init; }

    private readonly Lazy<IReadOnlyList<FileInfo>> _downloads = new(() =>
    {
        try
        {
            if (string.IsNullOrEmpty(Env.Downloads) || !Directory.Exists(Env.Downloads))
                return Array.Empty<FileInfo>();
            return new DirectoryInfo(Env.Downloads)
                .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .ToList();
        }
        catch
        {
            return Array.Empty<FileInfo>();
        }
    });

    public IReadOnlyList<FileInfo> DownloadFiles => _downloads.Value;
}

public sealed record ScanStep(string Id, string Title, Func<ScanContext, CleanupCategory?> Run);

public sealed class SpaceNode
{
    public string Name { get; set; } = "";
    public string FullPath { get; set; } = "";
    public long Size { get; set; }
    public long FileBytes { get; set; }
    public int FileCount { get; set; }
    public SpaceNode? Parent { get; init; }
    public List<SpaceNode> Children { get; set; } = new();
}

public sealed record BigFile(string Path, long Size);

public sealed record SteamGame(string AppId, string Name, long Size, DateTime? LastPlayed, string InstallPath);

public sealed record DuplicateFileEntry(string FullPath, string DirectoryPath, string FileName, long Size, DateTime LastWriteTime);

public sealed class DuplicateGroup
{
    public string Hash { get; init; } = "";
    public long FileSize { get; init; }
    public IReadOnlyList<DuplicateFileEntry> Files { get; init; } = Array.Empty<DuplicateFileEntry>();
    public long WastedBytes => FileSize * Math.Max(0, Files.Count - 1);
}
