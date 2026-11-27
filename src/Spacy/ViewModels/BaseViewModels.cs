using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Spacy.Core;

namespace Spacy.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Predicate<T?>? _canExecute;

    public RelayCommand(Action<T?> execute, Predicate<T?>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => _canExecute?.Invoke((T?)parameter) ?? true;
    public void Execute(object? parameter) => _execute((T?)parameter);
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public enum NavSection
{
    Cleanup,
    SpaceMap,
    Duplicates,
    Settings
}

public enum CleanPhase
{
    Home,
    Scanning,
    Results,
    Cleaning,
    Done
}

public enum StepState
{
    Pending,
    Active,
    Done,
    Empty,
    Locked
}

public static class ThemeManager
{
    public static SpacyThemeId CurrentTheme { get; private set; } = SpacyThemeId.FluentBlue;
    public static bool IsDark { get; private set; } = true;

    public static void Apply(SpacyThemeId theme, bool dark = true)
    {
        CurrentTheme = theme;
        IsDark = dark;

        if (Application.Current == null) return;
        var res = Application.Current.Resources;

        // Curated high-craft Dark (Obsidian Zinc) & Light (Warm Alabaster) palettes
        Color bg = dark ? Color.FromRgb(13, 15, 20) : Color.FromRgb(246, 247, 249);
        Color surface = dark ? Color.FromRgb(21, 24, 31) : Color.FromRgb(255, 255, 255);
        Color surfaceAlt = dark ? Color.FromRgb(27, 31, 40) : Color.FromRgb(241, 243, 246);
        Color surfaceHover = dark ? Color.FromRgb(33, 38, 49) : Color.FromRgb(234, 237, 242);
        Color border = dark ? Color.FromRgb(38, 43, 54) : Color.FromRgb(226, 230, 236);
        Color borderStrong = dark ? Color.FromRgb(56, 63, 79) : Color.FromRgb(203, 210, 220);

        Color text = dark ? Color.FromRgb(243, 244, 246) : Color.FromRgb(17, 24, 39);
        Color subText = dark ? Color.FromRgb(156, 163, 175) : Color.FromRgb(100, 116, 139);
        Color muted = dark ? Color.FromRgb(107, 114, 128) : Color.FromRgb(148, 163, 184);

        Color accent = theme switch
        {
            SpacyThemeId.SlateTeal => dark ? Color.FromRgb(45, 212, 191) : Color.FromRgb(13, 148, 136),
            SpacyThemeId.GraphiteCopper => dark ? Color.FromRgb(245, 158, 11) : Color.FromRgb(217, 119, 6),
            _ => dark ? Color.FromRgb(56, 189, 248) : Color.FromRgb(37, 99, 235)
        };
        Color onAccent = dark ? Color.FromRgb(8, 12, 18) : Color.FromRgb(255, 255, 255);

        Color success = dark ? Color.FromRgb(52, 211, 153) : Color.FromRgb(5, 150, 105);
        Color warn = dark ? Color.FromRgb(251, 191, 36) : Color.FromRgb(217, 119, 6);
        Color danger = dark ? Color.FromRgb(251, 113, 133) : Color.FromRgb(225, 29, 72);

        res["BgColor"] = bg;
        res["BgBrush"] = FrozenBrush(bg);
        res["CardBgBrush"] = FrozenBrush(surface);
        res["CardAltBrush"] = FrozenBrush(surfaceAlt);
        res["HoverBgBrush"] = FrozenBrush(surfaceHover);
        res["BorderBrush"] = FrozenBrush(border);
        res["BorderStrongBrush"] = FrozenBrush(borderStrong);
        res["TrackBrush"] = FrozenBrush(dark ? Color.FromRgb(35, 40, 51) : Color.FromRgb(229, 231, 235));

        res["TextBrush"] = FrozenBrush(text);
        res["SubTextBrush"] = FrozenBrush(subText);
        res["MutedBrush"] = FrozenBrush(muted);

        res["AccentColor"] = accent;
        res["AccentBrush"] = FrozenBrush(accent);
        res["OnAccentBrush"] = FrozenBrush(onAccent);
        res["AccentSoftBrush"] = FrozenBrush(Color.FromArgb(dark ? (byte)28 : (byte)22, accent.R, accent.G, accent.B));
        res["Accent2Brush"] = FrozenBrush(subText);

        res["SuccessBrush"] = FrozenBrush(success);
        res["SuccessSoftBrush"] = FrozenBrush(Color.FromArgb(dark ? (byte)28 : (byte)22, success.R, success.G, success.B));
        res["WarnBrush"] = FrozenBrush(warn);
        res["WarnSoftBrush"] = FrozenBrush(Color.FromArgb(dark ? (byte)28 : (byte)22, warn.R, warn.G, warn.B));
        res["DangerBrush"] = FrozenBrush(danger);
        res["DangerSoftBrush"] = FrozenBrush(Color.FromArgb(dark ? (byte)28 : (byte)22, danger.R, danger.G, danger.B));
        res["MutedSoftBrush"] = FrozenBrush(Color.FromArgb(dark ? (byte)32 : (byte)20, muted.R, muted.G, muted.B));

        res["ModalBackdropBrush"] = FrozenBrush(dark ? Color.FromArgb(165, 6, 8, 12) : Color.FromArgb(110, 15, 23, 42));

        // Sync Windows DWM Dark/Light titlebar attribute on live windows
        foreach (Window win in Application.Current.Windows)
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int useDark = dark ? 1 : 0;
                int round = 2;
                try
                {
                    Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                    Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
                }
                catch { }
            }
        }
    }

    private static SolidColorBrush FrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Brush Brush(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.DodgerBlue;
}

public sealed class DriveVM : ObservableObject
{
    private long _total;
    private long _free;
    private bool _isSpaceSelected;

    public string Root { get; }
    public string VolumeLabel { get; }
    public string Letter => Root.TrimEnd('\\');
    public string Title => string.IsNullOrWhiteSpace(VolumeLabel) ? $"Local Disk ({Letter})" : $"{VolumeLabel} ({Letter})";
    public long Total => _total;
    public long Free => _free;
    public long Used => Math.Max(0, _total - _free);
    public double UsedFraction => _total > 0 ? Math.Clamp((double)Used / _total, 0, 1) : 0;
    public int PercentFull => (int)Math.Round(UsedFraction * 100);
    public string FreeNumberText => FormatNumberOnly(_free);
    public string FreeUnitText => FormatUnitOnly(_free);
    public string FreeOfTotalText => $"free of {Format.Bytes(_total)}";
    public string FreeText => $"{Format.Bytes(_free)} free";
    public string UsedOfTotalText => $"{Format.Bytes(Used)} used of {Format.Bytes(_total)}";
    public string PercentText => $"{PercentFull}% used";

    public string StatusText => PercentFull >= 90 ? "Nearly full" : (PercentFull >= 78 ? "Getting tight" : "Healthy");
    public Brush StatusBg => ThemeManager.Brush(PercentFull >= 90 ? "DangerSoftBrush" : (PercentFull >= 78 ? "WarnSoftBrush" : "SuccessSoftBrush"));
    public Brush StatusFg => ThemeManager.Brush(PercentFull >= 90 ? "DangerBrush" : (PercentFull >= 78 ? "WarnBrush" : "SuccessBrush"));

    public bool IsSpaceSelected
    {
        get => _isSpaceSelected;
        set => Set(ref _isSpaceSelected, value);
    }

    public Brush BarBrush => PercentFull >= 90
        ? ThemeManager.Brush("DangerBrush")
        : PercentFull >= 78
            ? ThemeManager.Brush("WarnBrush")
            : ThemeManager.Brush("AccentBrush");

    public DriveVM(string root, string label, long total, long free)
    {
        Root = root;
        VolumeLabel = label;
        _total = total;
        _free = free;
    }

    public void Update(long total, long free)
    {
        _total = total;
        _free = free;
        Raise(nameof(Total));
        Raise(nameof(Free));
        Raise(nameof(Used));
        Raise(nameof(UsedFraction));
        Raise(nameof(PercentFull));
        Raise(nameof(FreeNumberText));
        Raise(nameof(FreeUnitText));
        Raise(nameof(FreeOfTotalText));
        Raise(nameof(FreeText));
        Raise(nameof(UsedOfTotalText));
        Raise(nameof(PercentText));
        Raise(nameof(StatusText));
        Raise(nameof(StatusBg));
        Raise(nameof(StatusFg));
        Raise(nameof(BarBrush));
    }

    private static string FormatNumberOnly(long bytes)
    {
        string s = Format.Bytes(bytes);
        int sp = s.IndexOf(' ');
        return sp > 0 ? s[..sp] : s;
    }

    private static string FormatUnitOnly(long bytes)
    {
        string s = Format.Bytes(bytes);
        int sp = s.IndexOf(' ');
        return sp > 0 ? s[(sp + 1)..] : "";
    }
}

public sealed class ScanStepVM : ObservableObject
{
    private StepState _state = StepState.Pending;
    private string _sizeText = "";

    public string Title { get; }

    public StepState State
    {
        get => _state;
        set
        {
            if (Set(ref _state, value))
            {
                Raise(nameof(IsPending));
                Raise(nameof(IsActive));
                Raise(nameof(IsDone));
                Raise(nameof(IsEmpty));
                Raise(nameof(IsLocked));
                Raise(nameof(Glyph));
                Raise(nameof(GlyphBrush));
            }
        }
    }

    public string SizeText { get => _sizeText; private set => Set(ref _sizeText, value); }

    public bool IsPending => State == StepState.Pending;
    public bool IsActive => State == StepState.Active;
    public bool IsDone => State == StepState.Done;
    public bool IsEmpty => State == StepState.Empty;
    public bool IsLocked => State == StepState.Locked;

    public string Glyph => State switch
    {
        StepState.Done => "\uE73E",
        StepState.Locked => "\uE72E",
        StepState.Empty => "\uE738",
        StepState.Active => "\uE895",
        _ => "\uEA3A"
    };

    public Brush GlyphBrush => ThemeManager.Brush(State switch
    {
        StepState.Done => "SuccessBrush",
        StepState.Locked => "WarnBrush",
        StepState.Active => "AccentBrush",
        _ => "MutedBrush"
    });

    public ScanStepVM(string title) => Title = title;

    public void Finish(CleanupCategory? cat)
    {
        if (cat == null || (!cat.Blocked && cat.Size <= 0))
        {
            State = StepState.Empty;
            SizeText = "—";
            return;
        }
        if (cat.Blocked)
        {
            State = StepState.Locked;
            SizeText = "Admin";
            return;
        }
        State = StepState.Done;
        SizeText = Format.Bytes(cat.Size);
    }
}
