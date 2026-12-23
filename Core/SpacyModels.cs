using System.IO;
using System.Text.Json;

namespace Spacy.Core;

public sealed class SpacySettings
{
    public string ThemeMode { get; set; } = "light"; // "light" | "dark"
    public int RefractionStrength { get; set; } = 85;
    public bool ReduceMotion { get; set; } = false;
    public double MinDuplicateMb { get; set; } = 1.0;
    public bool OneFileSystem { get; set; } = true;
    public bool ConfirmBeforeTrash { get; set; } = true;
    public List<string> ExcludedFolders { get; set; } =
    [
        @"C:\Windows\WinSxS",
        @"C:\$Recycle.Bin",
        @"C:\System Volume Information"
    ];
}

public sealed class DriveOverview
{
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public string Label { get; init; } = "";
    public string DriveType { get; init; } = "";
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }
    public long UsedBytes { get; init; }
    public double UsedPercent { get; init; }
}

public sealed class QuickPlace
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public string Kind { get; init; } = "";
}

public sealed class FileItemDto
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public bool IsDir { get; init; }
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public string Category { get; init; } = "other";
    public long ModifiedMs { get; init; }
    public List<FileItemDto> Children { get; set; } = [];
}

public sealed class CategoryStatDto
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public long Bytes { get; set; }
    public int Count { get; set; }
    public List<FileItemDto> TopFiles { get; set; } = [];
}

public sealed class ScanResultDto
{
    public string RootPath { get; init; } = "";
    public long TotalBytes { get; init; }
    public int TotalFiles { get; init; }
    public int TotalFolders { get; init; }
    public int UnreadableCount { get; init; }
    public long ElapsedMs { get; init; }
    public FileItemDto RootNode { get; init; } = new();
    public List<CategoryStatDto> Categories { get; init; } = [];
    public List<FileItemDto> LargestFiles { get; init; } = [];
}

public sealed class DuplicateFileDto
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public string Directory { get; init; } = "";
    public long ModifiedMs { get; init; }
}

public sealed class DuplicateGroupDto
{
    public string Hash { get; init; } = "";
    public long SizeEach { get; init; }
    public long WastedBytes { get; init; }
    public List<DuplicateFileDto> Files { get; init; } = [];
}

public sealed class JunkBucketDto
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Path { get; init; } = "";
    public long Bytes { get; init; }
    public long FileCount { get; init; }
    public bool SafeAutoClean { get; init; }
}

public static class SettingsStore
{
    private static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spacy");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static SpacySettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<SpacySettings>(File.ReadAllText(FilePath));
                if (loaded != null) return loaded;
            }
        }
        catch { }
        return new SpacySettings();
    }

    public static void Save(SpacySettings settings)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Opts));
        }
        catch { }
    }
}
