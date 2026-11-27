using System;
using System.IO;
using System.Text.Json;

namespace Spacy.Core;

public sealed record Preferences
{
    public bool RunInBackground { get; init; }
    public bool LowSpaceAlerts { get; init; }
    public bool WeeklyChecks { get; init; }
    public int LowSpaceGB { get; init; } = 15;
    public int CheckEveryMinutes { get; init; } = 30;
    public bool RecycleDownloads { get; init; } = true;
    public bool DarkMode { get; init; } = true;
    public SpacyThemeId Theme { get; init; } = SpacyThemeId.WindowsSystem;
    public bool AnimationsEnabled { get; init; } = true;
    public DateTimeOffset? SnoozedUntil { get; init; }
    public DateTimeOffset? LastNotification { get; init; }
    public DateTimeOffset? LastWeeklyCheck { get; init; }

    public Preferences Normalize() => this with
    {
        LowSpaceGB = Math.Clamp(LowSpaceGB, 1, 500),
        CheckEveryMinutes = CheckEveryMinutes == 60 ? 60 : 30
    };
}

public sealed class PreferencesStore(string path)
{
    public static string DefaultPath => Path.Combine(Env.Local, "Spacy", "settings.json");
    public string? LoadError { get; private set; }

    public Preferences Load()
    {
        try
        {
            if (!File.Exists(path)) return new Preferences();
            return (JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new Preferences()).Normalize();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
        {
            LoadError = "Could not read saved Spacy settings; using defaults.";
            return new Preferences();
        }
    }

    public void Save(Preferences preferences)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(preferences.Normalize(), new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, overwrite: true);
            SweepOldTemps(tmp);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        LoadError = null;
    }

    private void SweepOldTemps(string current)
    {
        try
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            string pat = Path.GetFileName(path) + ".*.tmp";
            foreach (string f in Directory.GetFiles(dir, pat))
            {
                if (f != current && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow - TimeSpan.FromHours(1))
                    File.Delete(f);
            }
        }
        catch { }
    }
}
