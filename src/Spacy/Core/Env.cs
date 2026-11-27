using System;
using System.IO;

namespace Spacy.Core;

public static class Env
{
    public static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    public static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    public static string ProgramFilesX86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    public static string Windows => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Temp => Path.GetTempPath();
    public static string SystemRoot => Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

    public static string Downloads =>
        Native.KnownFolder(Native.DownloadsFolder) ?? Path.Combine(UserProfile, "Downloads");

    public static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public static string Pictures => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    public static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

    public static string L(params string[] p) => Path.Combine(new[] { Local }.Concat(p).ToArray());
    public static string R(params string[] p) => Path.Combine(new[] { Roaming }.Concat(p).ToArray());
    public static string PD(params string[] p) => Path.Combine(new[] { ProgramData }.Concat(p).ToArray());
    public static string W(params string[] p) => Path.Combine(new[] { Windows }.Concat(p).ToArray());
    public static string U(params string[] p) => Path.Combine(new[] { UserProfile }.Concat(p).ToArray());
}
