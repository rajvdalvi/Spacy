using System;
using System.Collections.Generic;

namespace Spacy.Core;

public static class DemoData
{
    public static List<(string Root, string Label, long Total, long Free)> Drives() => new()
    {
        ("C:\\", "Windows", 1_000_000_000_000L, 148_000_000_000L),
        ("D:\\", "Data", 2_000_000_000_000L, 840_000_000_000L)
    };

    public static CleanupCategory? Category(string id)
    {
        var cat = Catalog.Create(id);
        switch (id)
        {
            case "browser":
                cat.Items.Add(new CleanupItem { Name = "Google Chrome", Size = 2_450_000_000L, Detail = "4,120 files" });
                cat.Items.Add(new CleanupItem { Name = "Microsoft Edge", Size = 1_180_000_000L, Detail = "1,840 files" });
                break;
            case "devcache":
                cat.Items.Add(new CleanupItem { Name = "Gradle & NuGet Caches", Size = 4_920_000_000L, Detail = "14,220 files" });
                cat.Items.Add(new CleanupItem { Name = "npm Cache", Size = 1_650_000_000L, Detail = "8,100 files" });
                break;
            case "temp":
                cat.Items.Add(new CleanupItem { Name = "User Temp Folder", Size = 1_890_000_000L, Detail = "630 files" });
                break;
            case "recycle":
                cat.Items.Add(new CleanupItem { Name = "Recycle Bin", Size = 3_120_000_000L, Detail = "48 items" });
                break;
            default:
                return null;
        }
        return cat;
    }

    public static SpaceNode SpaceTree()
    {
        var root = new SpaceNode { Name = "Cosmic NVMe (C:)", FullPath = "C:\\", Size = 852_000_000_000L };
        root.Children = new List<SpaceNode>
        {
            new() { Name = "Users", FullPath = "C:\\Users", Size = 340_000_000_000L, Parent = root },
            new() { Name = "Program Files", FullPath = "C:\\Program Files", Size = 245_000_000_000L, Parent = root },
            new() { Name = "Games", FullPath = "C:\\Games", Size = 165_000_000_000L, Parent = root },
            new() { Name = "Windows", FullPath = "C:\\Windows", Size = 62_000_000_000L, Parent = root },
            new() { Name = "Projects", FullPath = "C:\\Projects", Size = 40_000_000_000L, Parent = root }
        };
        return root;
    }

    public static IReadOnlyList<BigFile> BigFiles() => new List<BigFile>
    {
        new("C:\\Users\\Demo\\Videos\\Render-4K-Master.mov", 18_400_000_000L),
        new("C:\\Users\\Demo\\Downloads\\UnrealEngine_5.5.zip", 11_200_000_000L),
        new("C:\\Games\\CyberHorizon\\pakchunk0.pak", 9_800_000_000L)
    };
}
