using System;
using System.Globalization;

namespace Spacy.Core;

public static class Format
{
    public static string Bytes(long b)
    {
        if (b < 0) b = 0;
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double val = b;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024.0;
            idx++;
        }
        return idx switch
        {
            0 => $"{b:N0} B",
            1 => $"{val:0.#} KB",
            2 => $"{val:0.#} MB",
            _ => $"{val:0.##} {units[idx]}"
        };
    }

    public static string Ago(DateTime dt)
    {
        var span = DateTime.Now - dt;
        if (span.TotalDays >= 365)
        {
            int y = Math.Max(1, (int)(span.TotalDays / 365));
            return y == 1 ? "1 year ago" : $"{y} years ago";
        }
        if (span.TotalDays >= 30)
        {
            int m = Math.Max(1, (int)(span.TotalDays / 30));
            return m == 1 ? "1 month ago" : $"{m} months ago";
        }
        int d = Math.Max(1, (int)span.TotalDays);
        return d == 1 ? "1 day ago" : $"{d} days ago";
    }

    public static string DateShort(DateTime dt) => dt.ToString("dd MMM yyyy", CultureInfo.CurrentCulture);
}
