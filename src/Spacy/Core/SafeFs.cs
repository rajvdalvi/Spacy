using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Spacy.Core;

internal static class SafeFs
{
    private const uint DELETE = 0x00010000;
    private const uint FILE_READ_ATTRIBUTES = 0x0080;
    private const uint FILE_WRITE_ATTRIBUTES = 0x0100;
    private const uint SHARE_ALL = 7u;
    private const uint OPEN_EXISTING = 3u;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    private const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    private const int FileDispositionInfo = 4;
    private const int FileDispositionInfoEx = 21;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string shortPath, StringBuilder longPath, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref uint info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte info, uint size);

    private static SafeFileHandle Open(string path, bool forDelete)
    {
        uint access = FILE_READ_ATTRIBUTES | (forDelete ? (DELETE | FILE_WRITE_ATTRIBUTES) : 0u);
        return CreateFileW("\\\\?\\" + path, access, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
    }

    private static string? FinalPath(SafeFileHandle h)
    {
        var sb = new StringBuilder(1024);
        uint len = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0u);
        if (len == 0) return null;
        if (len > sb.Capacity)
        {
            sb = new StringBuilder((int)len + 1);
            len = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0u);
            if (len == 0 || len > sb.Capacity) return null;
        }
        string s = sb.ToString();
        if (s.StartsWith("\\\\?\\UNC\\", StringComparison.Ordinal)) return "\\\\" + s[8..];
        return s.StartsWith("\\\\?\\", StringComparison.Ordinal) ? s[4..] : s;
    }

    private static string? LongPath(string path)
    {
        string full = Path.GetFullPath(path);
        var sb = new StringBuilder(1024);
        uint len = GetLongPathNameW("\\\\?\\" + full, sb, (uint)sb.Capacity);
        if (len == 0 || len > sb.Capacity) return null;
        string s = sb.ToString();
        return s.StartsWith("\\\\?\\", StringComparison.Ordinal) ? s[4..] : s;
    }

    private static string Trim(string p) => p.Length <= 3 ? p : p.TrimEnd('\\');

    public static string? TrustedPath(string path)
    {
        try
        {
            string? longPath = LongPath(path);
            if (longPath == null) return null;
            using SafeFileHandle h = Open(longPath, forDelete: false);
            if (h.IsInvalid) return null;
            string? final = FinalPath(h);
            if (final == null || !string.Equals(Trim(final), Trim(longPath), StringComparison.OrdinalIgnoreCase))
                return null;
            return (File.GetAttributes(longPath) & FileAttributes.ReparsePoint) != 0 ? null : Trim(final);
        }
        catch
        {
            return null;
        }
    }

    public static bool IsInside(string real, string root) =>
        string.Equals(real, root, StringComparison.OrdinalIgnoreCase) ||
        real.StartsWith(root.EndsWith('\\') ? root : root + "\\", StringComparison.OrdinalIgnoreCase);

    public static bool Delete(string path, string trustedRoot)
    {
        try
        {
            using SafeFileHandle h = Open(Path.GetFullPath(path), forDelete: true);
            if (h.IsInvalid) return false;
            string? final = FinalPath(h);
            if (final == null || !IsInside(Trim(final), trustedRoot)) return false;
            uint flags = 19u;
            if (SetFileInformationByHandle(h, FileDispositionInfoEx, ref flags, 4u)) return true;
            byte deleteFlag = 1;
            return SetFileInformationByHandle(h, FileDispositionInfo, ref deleteFlag, 1u);
        }
        catch
        {
            return false;
        }
    }
}
