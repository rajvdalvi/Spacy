using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spacy.Core;
using Spacy.Services;

namespace Spacy.ViewModels;

public sealed class MainVM : ObservableObject
{
    private bool _busy;
    private long _demoFreed;
    private NavSection _activeSection = NavSection.Cleanup;
    private CleanPhase _phase = CleanPhase.Home;

    private string _scanStep = "";
    private long _scanFound;
    private double _cleanProgress;
    private string _cleanStep = "";
    private long _freed;
    private long _skipped;
    private long _recycled;
    private double _beforeFraction;
    private double _afterFraction;
    private string _beforeText = "";
    private string _afterText = "";
    private string _doneSubtitle = "";
    private Brush? _beforeBrush;

    private TaskCompletionSource<bool>? _confirm;
    private bool _confirmVisible;
    private string _confirmTitle = "";
    private string _confirmBody = "";
    private string _confirmYesText = "";

    private string _toastText = "";
    private bool _toastVisible;
    private int _toastId;

    private Preferences _prefs = new();
    private bool _startupEnabled;
    private bool _startupBlocked;
    private string? _startupNote;

    public Action<Preferences>? SavePreferencesHook { get; set; }
    public event Action? ShareRequested;

    public bool IsDemo { get; }
    public bool IsAdmin { get; }
    public bool ShowAdminBadge => IsAdmin && !IsDemo;

    public SpaceMapVM SpaceMap { get; }
    public DuplicateFinderVM Duplicates { get; }

    public ObservableCollection<DriveVM> Drives { get; } = new();
    public DriveVM? SystemDrive { get; private set; }
    public IEnumerable<DriveVM> OtherDrives => Drives.Where(d => d != SystemDrive);
    public bool HasOtherDrives => OtherDrives.Any();

    public ObservableCollection<ScanStepVM> ScanSteps { get; } = new();
    public ObservableCollection<CategoryVM> Categories { get; } = new();

    public NavSection ActiveSection
    {
        get => _activeSection;
        set
        {
            if (Set(ref _activeSection, value))
            {
                Raise(nameof(IsCleanupSection));
                Raise(nameof(IsSpaceSection));
                Raise(nameof(IsDuplicatesSection));
                Raise(nameof(IsSettingsSection));
                if (value == NavSection.SpaceMap)
                    SpaceMap.EnsureScanned();
                else if (value == NavSection.Settings)
                    _ = LoadStartupStatusAsync();
            }
        }
    }

    public bool IsCleanupSection { get => ActiveSection == NavSection.Cleanup; set { if (value) ActiveSection = NavSection.Cleanup; } }
    public bool IsSpaceSection { get => ActiveSection == NavSection.SpaceMap; set { if (value) ActiveSection = NavSection.SpaceMap; } }
    public bool IsDuplicatesSection { get => ActiveSection == NavSection.Duplicates; set { if (value) ActiveSection = NavSection.Duplicates; } }
    public bool IsSettingsSection { get => ActiveSection == NavSection.Settings; set { if (value) ActiveSection = NavSection.Settings; } }

    public CleanPhase Phase
    {
        get => _phase;
        private set
        {
            if (Set(ref _phase, value))
            {
                Raise(nameof(IsHomePhase));
                Raise(nameof(IsScanningPhase));
                Raise(nameof(IsResultsPhase));
                Raise(nameof(IsCleaningPhase));
                Raise(nameof(IsDonePhase));
            }
        }
    }

    public bool IsHomePhase => Phase == CleanPhase.Home;
    public bool IsScanningPhase => Phase == CleanPhase.Scanning;
    public bool IsResultsPhase => Phase == CleanPhase.Results;
    public bool IsCleaningPhase => Phase == CleanPhase.Cleaning;
    public bool IsDonePhase => Phase == CleanPhase.Done;

    public string ScanStep { get => _scanStep; private set => Set(ref _scanStep, value); }
    public long ScanFound { get => _scanFound; private set => Set(ref _scanFound, value); }
    public double CleanProgress { get => _cleanProgress; private set => Set(ref _cleanProgress, value); }
    public string CleanStep { get => _cleanStep; private set => Set(ref _cleanStep, value); }

    public long Freed { get => _freed; private set { if (Set(ref _freed, value)) Raise(nameof(FreedText)); } }
    public string FreedText => Format.Bytes(_freed);
    public long Skipped { get => _skipped; private set { if (Set(ref _skipped, value)) { Raise(nameof(HasSkipped)); Raise(nameof(SkippedText)); } } }
    public bool HasSkipped => _skipped > 0;
    public string SkippedText => $"{Format.Bytes(_skipped)} skipped (currently locked by running apps)";
    public long Recycled { get => _recycled; private set { if (Set(ref _recycled, value)) { Raise(nameof(HasRecycled)); Raise(nameof(RecycledText)); } } }
    public bool HasRecycled => _recycled > 0;
    public string RecycledText => $"{Format.Bytes(_recycled)} moved safely to Recycle Bin";

    public double BeforeFraction { get => _beforeFraction; private set => Set(ref _beforeFraction, value); }
    public double AfterFraction { get => _afterFraction; private set => Set(ref _afterFraction, value); }
    public string BeforeText { get => _beforeText; private set => Set(ref _beforeText, value); }
    public string AfterText { get => _afterText; private set => Set(ref _afterText, value); }
    public string DoneSubtitle { get => _doneSubtitle; private set => Set(ref _doneSubtitle, value); }
    public Brush? BeforeBrush { get => _beforeBrush; private set => Set(ref _beforeBrush, value); }

    public long SafeTotal => Categories.Where(c => c.IsSafe && c.CanSelect).Sum(c => c.Size);
    public long ReviewTotal => Categories.Where(c => !c.IsSafe && !c.IsBlocked).Sum(c => c.Size);
    public string SafeTotalText => Format.Bytes(SafeTotal);
    public string ReviewTotalText => Format.Bytes(ReviewTotal);
    public long SelectedTotal => Categories.Sum(c => c.SelectedSize);
    public string SelectedTotalText => Format.Bytes(SelectedTotal);
    public bool NothingFound => Categories.Count == 0;
    public bool ShowAdminBanner => Categories.Any(c => c.IsBlocked);
    public string CleanButtonText => SelectedTotal > 0 ? $"Reclaim {Format.Bytes(SelectedTotal)}" : "Pick categories to clean";

    // Preferences bindings
    public Preferences CurrentPreferences => _prefs;
    public bool DarkMode
    {
        get => _prefs.DarkMode;
        set => UpdatePrefs(_prefs with { DarkMode = value });
    }
    public SpacyThemeId SelectedTheme
    {
        get => _prefs.Theme;
        set => UpdatePrefs(_prefs with { Theme = value });
    }
    public bool AnimationsEnabled
    {
        get => _prefs.AnimationsEnabled;
        set => UpdatePrefs(_prefs with { AnimationsEnabled = value });
    }
    public bool RunInBackground
    {
        get => _prefs.RunInBackground;
        set => UpdatePrefs(_prefs with { RunInBackground = value });
    }
    public bool LowSpaceAlerts
    {
        get => _prefs.LowSpaceAlerts;
        set => UpdatePrefs(_prefs with { LowSpaceAlerts = value });
    }
    public bool WeeklyChecks
    {
        get => _prefs.WeeklyChecks;
        set => UpdatePrefs(_prefs with { WeeklyChecks = value });
    }
    public bool RecycleDownloads
    {
        get => _prefs.RecycleDownloads;
        set => UpdatePrefs(_prefs with { RecycleDownloads = value });
    }
    public int LowSpaceGB
    {
        get => _prefs.LowSpaceGB;
        set => UpdatePrefs(_prefs with { LowSpaceGB = value });
    }
    public int CheckEveryMinutes
    {
        get => _prefs.CheckEveryMinutes;
        set => UpdatePrefs(_prefs with { CheckEveryMinutes = value });
    }
    public bool IsEvery30Mins
    {
        get => _prefs.CheckEveryMinutes == 30;
        set { if (value) CheckEveryMinutes = 30; }
    }
    public bool IsEvery60Mins
    {
        get => _prefs.CheckEveryMinutes == 60;
        set { if (value) CheckEveryMinutes = 60; }
    }

    public bool StartupEnabled
    {
        get => _startupEnabled;
        set => _ = ToggleStartupAsync(value);
    }
    public bool StartupBlocked { get => _startupBlocked; private set => Set(ref _startupBlocked, value); }
    public string? StartupNote { get => _startupNote; private set => Set(ref _startupNote, value); }

    public bool ConfirmVisible { get => _confirmVisible; private set => Set(ref _confirmVisible, value); }
    public string ConfirmTitle { get => _confirmTitle; private set => Set(ref _confirmTitle, value); }
    public string ConfirmBody { get => _confirmBody; private set => Set(ref _confirmBody, value); }
    public string ConfirmYesText { get => _confirmYesText; private set => Set(ref _confirmYesText, value); }

    public string ToastText { get => _toastText; private set => Set(ref _toastText, value); }
    public bool ToastVisible { get => _toastVisible; private set => Set(ref _toastVisible, value); }

    public RelayCommand ScanCommand { get; }
    public RelayCommand CleanCommand { get; }
    public RelayCommand RestartAdminCommand { get; }
    public RelayCommand ShareCommand { get; }
    public RelayCommand HomeCommand { get; }
    public RelayCommand ConfirmYesCommand { get; }
    public RelayCommand ConfirmNoCommand { get; }
    public ICommand ProfileSafeBoostCommand { get; }
    public ICommand ProfileDevCleanCommand { get; }
    public ICommand ProfileSelectNoneCommand { get; }
    public ICommand SelectThemeCommand { get; }
    public ICommand OpenStartupSettingsCommand { get; }
    public ICommand OpenNotificationSettingsCommand { get; }
    public ICommand ToggleDarkModeCommand { get; }
    public ICommand OpenSettingsCommand { get; }

    public MainVM(bool demo = false)
    {
        IsDemo = demo;
        IsAdmin = Admin.IsElevated;
        SpaceMap = new SpaceMapVM(this);
        Duplicates = new DuplicateFinderVM(this);

        ScanCommand = new RelayCommand(() => _ = ScanAsync());
        CleanCommand = new RelayCommand(() => _ = CleanAsync(), () => SelectedTotal > 0);
        RestartAdminCommand = new RelayCommand(RestartAsAdmin);
        ShareCommand = new RelayCommand(() => ShareRequested?.Invoke());
        HomeCommand = new RelayCommand(() => { ActiveSection = NavSection.Cleanup; Phase = CleanPhase.Home; RefreshDrives(); });
        ConfirmYesCommand = new RelayCommand(() => CloseConfirm(true));
        ConfirmNoCommand = new RelayCommand(() => CloseConfirm(false));

        ProfileSafeBoostCommand = new RelayCommand(() => ApplyProfile(includeDev: false));
        ProfileDevCleanCommand = new RelayCommand(() => ApplyProfile(includeDev: true));
        ProfileSelectNoneCommand = new RelayCommand(() =>
        {
            foreach (var c in Categories) c.SetSelectedSilent(false);
            Recalc();
        });
        SelectThemeCommand = new RelayCommand<string>(id =>
        {
            if (Enum.TryParse<SpacyThemeId>(id, out var parsed))
                SelectedTheme = parsed;
        });
        OpenStartupSettingsCommand = new RelayCommand(() => Shell.Open("ms-settings:startupapps"));
        OpenNotificationSettingsCommand = new RelayCommand(() => Shell.Open("ms-settings:notifications"));
        ToggleDarkModeCommand = new RelayCommand(() => DarkMode = !DarkMode);
        OpenSettingsCommand = new RelayCommand(() => ActiveSection = NavSection.Settings);

        RefreshDrives();
        LoadPreferences(new PreferencesStore(PreferencesStore.DefaultPath).Load());
    }

    public void LoadPreferences(Preferences p)
    {
        _prefs = p.Normalize();
        ThemeManager.Apply(_prefs.Theme, _prefs.DarkMode);
        RaiseAllPrefs();
        _ = LoadStartupStatusAsync();
    }

    private void UpdatePrefs(Preferences next)
    {
        _prefs = next.Normalize();
        SavePreferencesHook?.Invoke(_prefs);
        ThemeManager.Apply(_prefs.Theme, _prefs.DarkMode);
        RaiseAllPrefs();
        RefreshDrives();
    }

    private void RaiseAllPrefs()
    {
        Raise(nameof(DarkMode));
        Raise(nameof(SelectedTheme));
        Raise(nameof(AnimationsEnabled));
        Raise(nameof(RunInBackground));
        Raise(nameof(LowSpaceAlerts));
        Raise(nameof(WeeklyChecks));
        Raise(nameof(RecycleDownloads));
        Raise(nameof(LowSpaceGB));
        Raise(nameof(CheckEveryMinutes));
        Raise(nameof(IsEvery30Mins));
        Raise(nameof(IsEvery60Mins));
    }

    private async Task LoadStartupStatusAsync()
    {
        if (IsDemo) return;
        try
        {
            var status = await StartupRegistration.ReadAsync();
            _startupEnabled = status.Enabled;
            StartupBlocked = status.Blocked;
            StartupNote = status.Message;
            Raise(nameof(StartupEnabled));
        }
        catch { }
    }

    private async Task ToggleStartupAsync(bool enable)
    {
        if (IsDemo)
        {
            _startupEnabled = enable;
            Raise(nameof(StartupEnabled));
            return;
        }
        try
        {
            var status = await StartupRegistration.SetEnabledAsync(enable);
            _startupEnabled = status.Enabled;
            StartupBlocked = status.Blocked;
            StartupNote = status.Message;
            Raise(nameof(StartupEnabled));
            if (enable && status.Enabled && !RunInBackground)
                RunInBackground = true;
        }
        catch (Exception ex)
        {
            ShowToast("Startup toggle failed: " + ex.Message);
        }
    }

    private void ApplyProfile(bool includeDev)
    {
        foreach (var c in Categories)
        {
            if (!c.CanSelect) continue;
            bool select = c.IsSafe && (c.Model.Id is not "shaders" and not "devcache" || includeDev);
            c.SetSelectedSilent(select);
        }
        Recalc();
        ShowToast(includeDev ? "Developer Deep Clean preset selected." : "Safe Boost preset selected.");
    }

    public void RefreshDrivesPublic() => RefreshDrives();

    private void RefreshDrives()
    {
        var raw = new List<(string Root, string Label, long Total, long Free)>();
        if (IsDemo)
        {
            foreach (var d in DemoData.Drives())
            {
                long free = d.Root == "C:\\" ? d.Free + _demoFreed : d.Free;
                raw.Add((d.Root, d.Label, d.Total, free));
            }
        }
        else
        {
            foreach (var di in DriveInfo.GetDrives())
            {
                try
                {
                    if (di.DriveType == DriveType.Fixed && di.IsReady)
                        raw.Add((di.Name, di.VolumeLabel, di.TotalSize, di.TotalFreeSpace));
                }
                catch { }
            }
        }

        foreach (var f in raw)
        {
            var existing = Drives.FirstOrDefault(d => string.Equals(d.Root, f.Root, StringComparison.OrdinalIgnoreCase));
            if (existing != null) existing.Update(f.Total, f.Free);
            else Drives.Add(new DriveVM(f.Root, f.Label, f.Total, f.Free));
        }

        SystemDrive ??= (IsDemo ? Drives.FirstOrDefault() : null)
            ?? Drives.FirstOrDefault(d => string.Equals(d.Root, Env.SystemRoot, StringComparison.OrdinalIgnoreCase))
            ?? Drives.FirstOrDefault();

        Raise(nameof(SystemDrive));
        Raise(nameof(OtherDrives));
        Raise(nameof(HasOtherDrives));
    }

    private async Task ScanAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            ScanSteps.Clear();
            foreach (var step in Scanner.Steps)
                ScanSteps.Add(new ScanStepVM(step.Title));

            ScanFound = 0;
            ActiveSection = NavSection.Cleanup;
            Phase = CleanPhase.Scanning;

            var ctx = new ScanContext { IsAdmin = IsAdmin };
            var results = new List<CleanupCategory>();

            for (int i = 0; i < Scanner.Steps.Count; i++)
            {
                var step = Scanner.Steps[i];
                var row = ScanSteps[i];
                row.State = StepState.Active;
                ScanStep = $"Scanning {step.Title.ToLowerInvariant()}...";

                var sw = Stopwatch.StartNew();
                CleanupCategory? cat = IsDemo
                    ? DemoData.Category(step.Id)
                    : await Task.Run(() => SafeRun(step, ctx));

                int minDelay = IsDemo ? 140 : 60;
                if (sw.ElapsedMilliseconds < minDelay)
                    await Task.Delay(minDelay - (int)sw.ElapsedMilliseconds);

                row.Finish(cat);
                if (cat != null)
                {
                    results.Add(cat);
                    if (cat.Safety == Safety.Safe && !cat.Blocked)
                        ScanFound += cat.Size;
                }
            }

            BuildCategories(results);
            await Task.Delay(260);
            Phase = CleanPhase.Results;
        }
        catch (Exception ex)
        {
            ShowToast("Scan hit an unexpected issue: " + ex.Message);
            Phase = CleanPhase.Home;
        }
        finally
        {
            _busy = false;
        }
    }

    private static CleanupCategory? SafeRun(ScanStep s, ScanContext c)
    {
        try { return s.Run(c); }
        catch { return null; }
    }

    private void BuildCategories(List<CleanupCategory> results)
    {
        Categories.Clear();
        var filtered = results.Where(c => c.Blocked || c.Size > 0).ToList();
        var ordered = filtered.Where(c => c.Safety == Safety.Safe && !c.Blocked).OrderByDescending(c => c.Size)
            .Concat(filtered.Where(c => c.Blocked))
            .Concat(filtered.Where(c => c.Safety == Safety.Review && !c.Blocked).OrderByDescending(c => c.Size));

        foreach (var cat in ordered)
            Categories.Add(new CategoryVM(cat, this));

        Raise(nameof(SafeTotal));
        Raise(nameof(ReviewTotal));
        Raise(nameof(SafeTotalText));
        Raise(nameof(ReviewTotalText));
        Raise(nameof(ShowAdminBanner));
        Raise(nameof(NothingFound));
        Recalc();
    }

    internal void Recalc()
    {
        Raise(nameof(SelectedTotal));
        Raise(nameof(SelectedTotalText));
        Raise(nameof(CleanButtonText));
        CleanCommand.RaiseCanExecuteChanged();
    }

    private async Task CleanAsync()
    {
        if (_busy) return;
        var jobs = Categories.Where(c => c.CanSelect)
            .Select(c => new CleanJob(c.Model, c.SelectedItems()))
            .Where(j => j.Items.Count > 0)
            .ToList();

        if (jobs.Count == 0) return;

        bool recycle = !IsDemo && _prefs.RecycleDownloads;
        var reviewItems = jobs.Where(j => j.Category.Safety == Safety.Review).SelectMany(j => j.Items).ToList();
        if (reviewItems.Count > 0)
        {
            long reviewBytes = reviewItems.Sum(i => i.Size);
            string summary = $"{reviewItems.Count:N0} items ({Format.Bytes(reviewBytes)})";
            bool confirmed = recycle
                ? await ConfirmAsync("Move Review Items to Recycle Bin?", $"{summary} will be sent safely to your Recycle Bin.", "Move to Bin")
                : await ConfirmAsync("Delete Selected Review Items?", $"{summary} will be permanently deleted.", "Delete Permanently");
            if (!confirmed) return;
        }

        _busy = true;
        try
        {
            var drive = SystemDrive;
            BeforeFraction = drive?.UsedFraction ?? 0;
            BeforeBrush = drive?.BarBrush;
            BeforeText = drive == null ? "" : $"{Format.Bytes(drive.Free)} free before";

            CleanProgress = 0;
            CleanStep = "Preparing safe cosmic cleanup...";
            Phase = CleanPhase.Cleaning;

            CleanResult res;
            if (IsDemo)
            {
                long total = jobs.Sum(j => j.Items.Sum(i => i.Size));
                long done = 0;
                foreach (var j in jobs)
                {
                    CleanStep = $"Cleaning {j.Category.Title.ToLowerInvariant()}...";
                    done += j.Items.Sum(i => i.Size);
                    CleanProgress = Math.Clamp((double)done / Math.Max(1, total), 0, 1);
                    await Task.Delay(260);
                }
                res = new CleanResult(total, 0, 32410, 0);
                _demoFreed += res.Freed;
            }
            else
            {
                var progress = new Progress<(double Fraction, string Step)>(p =>
                {
                    CleanProgress = p.Fraction;
                    CleanStep = p.Step;
                });
                res = await Task.Run(() => Cleaner.Run(jobs, progress, recycle));
                await Task.Delay(350);
            }

            Freed = res.Freed + res.Recycled;
            Skipped = res.Skipped;
            Recycled = res.Recycled;
            RefreshDrives();

            AfterFraction = drive?.UsedFraction ?? 0;
            AfterText = drive == null ? "" : $"{Format.Bytes(drive.Free)} free now";
            DoneSubtitle = drive == null ? "" : $"{drive.Letter} now has {Format.Bytes(drive.Free)} available";
            Phase = CleanPhase.Done;
        }
        catch (Exception ex)
        {
            ShowToast("Cleanup stopped: " + ex.Message);
            Phase = CleanPhase.Results;
        }
        finally
        {
            _busy = false;
        }
    }

    internal async void TurnOffHibernationAsync(CategoryVM cat)
    {
        if (_busy) return;
        long size = cat.Size;
        if (!await ConfirmAsync("Disable Windows Hibernation?", $"Disabling Hibernate frees {Format.Bytes(size)} instantly by removing hiberfil.sys. Normal Sleep stays enabled.", "Disable Hibernate"))
            return;

        _busy = true;
        try
        {
            bool ok = IsDemo || (await Hibernation.SetAsync(false) && !Hibernation.IsOn);
            if (!ok)
            {
                ShowToast("Hibernation unchanged (UAC elevation cancelled or denied).");
                return;
            }
            Categories.Remove(cat);
            RefreshDrives();
            Raise(nameof(ReviewTotal));
            Raise(nameof(ReviewTotalText));
            Raise(nameof(NothingFound));
            Recalc();
            ShowToast($"Reclaimed {Format.Bytes(size)} by disabling hibernation.");
        }
        finally
        {
            _busy = false;
        }
    }

    private void RestartAsAdmin()
    {
        if (IsDemo) { ShowToast("Admin restart disabled in demo mode."); return; }
        if (Admin.RestartElevated("--scan")) Application.Current.Shutdown();
        else ShowToast("Elevation cancelled — standard cleanup still works!");
    }

    public Task<bool> ConfirmExternalAsync(string title, string body, string yesText) =>
        ConfirmAsync(title, body, yesText);

    private Task<bool> ConfirmAsync(string title, string body, string yes)
    {
        ConfirmTitle = title;
        ConfirmBody = body;
        ConfirmYesText = yes;
        _confirm = new TaskCompletionSource<bool>();
        ConfirmVisible = true;
        return _confirm.Task;
    }

    private void CloseConfirm(bool result)
    {
        ConfirmVisible = false;
        _confirm?.TrySetResult(result);
        _confirm = null;
    }

    public async void ShowToast(string text)
    {
        ToastText = text;
        int id = ++_toastId;
        ToastVisible = true;
        await Task.Delay(3400);
        if (id == _toastId) ToastVisible = false;
    }
}
