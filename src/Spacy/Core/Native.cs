using System;
using System.Runtime.InteropServices;

namespace Spacy.Core;

internal static class Native
{
    internal struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SHFILEOPSTRUCT
    {
        public nint hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public nint hNameMappings;
        public string? lpszProgressTitle;
    }

    internal struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    public const uint SHERB_NOCONFIRMATION = 1u;
    public const uint SHERB_NOPROGRESSUI = 2u;
    public const uint SHERB_NOSOUND = 4u;
    private const uint FO_DELETE = 3u;
    private const ushort FOF_SILENT = 4;
    private const ushort FOF_NOCONFIRMATION = 16;
    private const ushort FOF_ALLOWUNDO = 64;
    private const ushort FOF_NOERRORUI = 1024;
    private const ushort FOF_WANTNUKEWARNING = 16384;

    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    public static readonly Guid DownloadsFolder = new("374DE290-123F-4565-9164-39C4925E467B");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHEmptyRecycleBin(nint hwnd, string? pszRootPath, uint dwFlags);

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, nint hToken, out nint ppszPath);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    public static TimeSpan IdleTime()
    {
        try
        {
            LASTINPUTINFO lii = new() { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref lii)) return TimeSpan.Zero;
            uint elapsedMs = unchecked((uint)Environment.TickCount - lii.dwTime);
            return TimeSpan.FromMilliseconds(elapsedMs);
        }
        catch
        {
            return TimeSpan.Zero;
        }
    }

    public static void EnableModernWindowFrame(nint hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            int backdrop = 3; // TransientWindow Acrylic / Mica-like backdrop on Win11
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
        }
        catch
        {
        }
    }

    public static bool SendToRecycleBin(string path)
    {
        SHFILEOPSTRUCT op = new()
        {
            wFunc = FO_DELETE,
            pFrom = path + "\0\0",
            fFlags = FOF_SILENT | FOF_NOCONFIRMATION | FOF_ALLOWUNDO | FOF_NOERRORUI | FOF_WANTNUKEWARNING
        };
        return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
    }

    public static string? KnownFolder(Guid id)
    {
        try
        {
            if (SHGetKnownFolderPath(id, 0u, IntPtr.Zero, out nint ppszPath) == 0)
            {
                try
                {
                    return Marshal.PtrToStringUni(ppszPath);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(ppszPath);
                }
            }
        }
        catch
        {
        }
        return null;
    }

    public static (long Size, long Items) QueryRecycleBin()
    {
        try
        {
            SHQUERYRBINFO info = new() { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            return SHQueryRecycleBin(null, ref info) == 0
                ? (info.i64Size, info.i64NumItems)
                : (0L, 0L);
        }
        catch
        {
            return (0L, 0L);
        }
    }
}
