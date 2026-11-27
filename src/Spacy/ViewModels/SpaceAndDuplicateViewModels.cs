using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Spacy.Core;

namespace Spacy.ViewModels;

public sealed record CrumbVM(string Name, bool IsFirst, ICommand Command);

public sealed class SpaceRowVM : ObservableObject
{
    public SpaceNode? Node { get; }
    public string Name { get; }
    public long Size { get; }
    public string SizeText => Format.Bytes(Size);
    public double BarFraction { get; private set; }
    public string ShareText { get; }
    public string Glyph { get; }
    public bool CanDrill { get; }
    public string? OpenPath { get; }
    public bool CanOpen => !string.IsNullOrEmpty(OpenPath);
    public bool IsLocked { get; }

    public Brush BarBrush => IsLocked
        ? ThemeManager.Brush("MutedBrush")
        : (BarFraction > 0.5 ? ThemeManager.Brush("AccentGradient") : ThemeManager.Brush("AccentBrush"));

    public Brush IconBrush => IsLocked
        ? ThemeManager.Brush("MutedBrush")
        : (CanDrill ? ThemeManager.Brush("AccentBrush") : ThemeManager.Brush("Accent2Brush"));

    public ICommand? OpenCommand { get; }
    public ICommand? OpenExplorerCommand { get; }
    public ICommand? CopyCommand { get; }
    public ICommand? RecycleCommand { get; }

    private SpaceRowVM(
        SpaceNode? node,
        string name,
        long size,
        long parentSize,
        string glyph,
        bool canDrill,
        string? openPath,
        bool locked,
        Action? drill,
        Action<string>? copy,
        Action<SpaceRowVM>? recycle)
    {
        Node = node;
        Name = name;
        Size = size;
        Glyph = glyph;
        CanDrill = canDrill;
        OpenPath = openPath;
        IsLocked = locked;

        double pct = parentSize > 0 ? Math.Clamp(size * 100.0 / parentSize, 0, 100) : 0;
        ShareText = pct < 0.1 ? "<0.1%" : $"{pct:0.#}%";
        BarFraction = pct / 100.0;

        if (drill != null) OpenCommand = new RelayCommand(drill);
        if (openPath != null) OpenExplorerCommand = new RelayCommand(() => Shell.Open(openPath));
        if (openPath != null && copy != null) CopyCommand = new RelayCommand(() => copy(openPath));
        if (node != null && recycle != null) RecycleCommand = new RelayCommand(() => recycle(this));
    }

    public static SpaceRowVM Folder(SpaceNode node, long parentSize, Action drill, Action<string> copy, Action<SpaceRowVM> recycle) =>
        new(node, node.Name, node.Size, parentSize, "\uE8B7", true, node.FullPath, false, drill, copy, recycle);

    public static SpaceRowVM Files(string label, long size, long parentSize, string path, Action<string> copy) =>
        new(null, label, size, parentSize, "\uE8A5", false, path, false, null, copy, null);

    public static SpaceRowVM Locked(string label, long size, long parentSize) =>
        new(null, label, size, parentSize, "\uE72E", false, null, true, null, null, null);
}

public sealed class BigFileVM : ObservableObject
{
    private readonly Action<BigFileVM>? _onRecycle;
    public BigFile Model { get; }
    public string Name => Path.GetFileName(Model.Path);
    public string Folder => Path.GetDirectoryName(Model.Path) ?? "";
    public string SizeText => Format.Bytes(Model.Size);

    public ICommand RevealCommand { get; }
    public ICommand RecycleCommand { get; }

    public BigFileVM(BigFile model, Action<BigFileVM>? onRecycle = null)
    {
        Model = model;
        _onRecycle = onRecycle;
        RevealCommand = new RelayCommand(() => Shell.Reveal(model.Path));
        RecycleCommand = new RelayCommand(() => _onRecycle?.Invoke(this));
    }
}

public sealed class SpaceMapVM : ObservableObject
{
    private readonly MainVM _main;
    private SpaceNode? _root;
    private SpaceNode? _current;
    private DriveVM? _drive;
    private DriveVM? _mapped;
    private long _unseen;
    private bool _scanning;
    private bool _hasData;
    private string _progress = "";
    private string _currentSize = "";
    private IReadOnlyList<SpaceNode> _treemapNodes = Array.Empty<SpaceNode>();

    private string? CurrentPath => _current == null ? null : (_current.Parent != null ? _current.FullPath : _drive?.Root);

    public ObservableCollection<DriveVM> Drives => _main.Drives;
    public ObservableCollection<SpaceRowVM> Rows { get; } = new();
    public ObservableCollection<CrumbVM> Crumbs { get; } = new();
    public ObservableCollection<BigFileVM> BigFiles { get; } = new();

    public IReadOnlyList<SpaceNode> TreemapNodes
    {
        get => _treemapNodes;
        private set => Set(ref _treemapNodes, value);
    }

    public bool IsScanning
    {
        get => _scanning;
        private set
        {
            if (Set(ref _scanning, value))
                Raise(nameof(ShowEmpty));
        }
    }

    public bool HasData
    {
        get => _hasData;
        private set
        {
            if (Set(ref _hasData, value))
            {
                Raise(nameof(ShowEmpty));
                Raise(nameof(ScanButtonText));
            }
        }
    }

    public bool ShowEmpty => !IsScanning && !HasData;
    public string ScanButtonText => HasData ? "Rescan Drive" : "Map Space";
    public string ProgressText { get => _progress; private set => Set(ref _progress, value); }
    public string CurrentSizeText { get => _currentSize; private set => Set(ref _currentSize, value); }
    public bool CanGoUp => _current?.Parent != null;

    public ICommand ScanCommand { get; }
    public ICommand SelectDriveCommand { get; }
    public ICommand UpCommand { get; }
    public ICommand OpenCurrentCommand { get; }
    public ICommand CopyCurrentCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand DrillNodeCommand { get; }

    public SpaceMapVM(MainVM main)
    {
        _main = main;
        ScanCommand = new RelayCommand(() => _ = ScanAsync());
        SelectDriveCommand = new RelayCommand<DriveVM>(d =>
        {
            if (d != null && !IsScanning)
            {
                Select(d);
                _ = ScanAsync();
            }
        });
        UpCommand = new RelayCommand(() =>
        {
            if (_current?.Parent != null) Navigate(_current.Parent);
        });
        OpenCurrentCommand = new RelayCommand(() =>
        {
            if (CurrentPath != null) Shell.Open(CurrentPath);
        });
        CopyCurrentCommand = new RelayCommand(() =>
        {
            if (CurrentPath != null) CopyPath(CurrentPath);
        });
        ExportCommand = new RelayCommand(Export);
        DrillNodeCommand = new RelayCommand<SpaceNode>(node =>
        {
            if (node != null && node.Children.Count > 0) Navigate(node);
            else if (node != null) Shell.Reveal(node.FullPath);
        });
    }

    public void EnsureScanned()
    {
        if (!HasData && !IsScanning) _ = ScanAsync();
    }

    private void Select(DriveVM d)
    {
        foreach (var dr in Drives) dr.IsSpaceSelected = dr == d;
        _drive = d;
    }

    private void CopyPath(string path)
    {
        try
        {
            Clipboard.SetText(path);
            _main.ShowToast("Path copied to clipboard.");
        }
        catch { }
    }

    private void Export()
    {
        if (_root == null || _drive == null) return;
        var dlg = new SaveFileDialog
        {
            FileName = $"spacy-space-report-{_drive.Letter.TrimEnd(':')}-{DateTime.Now:yyyy-MM-dd}",
            DefaultExt = ".html",
            Filter = "Interactive HTML Report (*.html)|*.html|Plain Text Report (*.txt)|*.txt"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            bool isHtml = Path.GetExtension(dlg.FileName).Equals(".html", StringComparison.OrdinalIgnoreCase);
            string content = isHtml
                ? SpaceReport.BuildHtml(_root, _drive.Root, BigFiles.Select(b => b.Model), _drive.Total, _drive.Free, DateTime.Now)
                : SpaceReport.BuildText(_root, _drive.Root, BigFiles.Select(b => b.Model), _drive.Total, _drive.Free, DateTime.Now);
            File.WriteAllText(dlg.FileName, content);
            _main.ShowToast("Space report saved.");
            Shell.Reveal(dlg.FileName);
        }
        catch (Exception ex)
        {
            _main.ShowToast("Could not export report: " + ex.Message);
        }
    }

    private async Task ScanAsync()
    {
        if (IsScanning) return;
        var drive = _drive ?? _main.SystemDrive;
        if (drive == null) return;

        Select(drive);
        IsScanning = true;
        HasData = false;
        ProgressText = "Preparing cosmic radar...";
        try
        {
            SpaceNode root;
            IReadOnlyList<BigFile> bigFiles;

            if (_main.IsDemo)
            {
                for (int i = 1; i <= 10; i++)
                {
                    ProgressText = $"{i * 42100:N0} files · {Format.Bytes((long)(i * 19.4 * 1_073_741_824L))}";
                    await Task.Delay(90);
                }
                root = DemoData.SpaceTree();
                bigFiles = DemoData.BigFiles();
            }
            else
            {
                var scanner = new SpaceScanner();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
                timer.Tick += (_, _) => ProgressText = $"{scanner.Files:N0} files · {Format.Bytes(scanner.Bytes)}";
                timer.Start();
                try { root = await Task.Run(() => scanner.Scan(drive.Root)); }
                finally { timer.Stop(); }
                bigFiles = scanner.BigFiles;
            }

            root.Name = drive.Title;
            _root = root;
            _mapped = drive;
            _unseen = Math.Max(0, drive.Used - root.Size);

            BigFiles.Clear();
            foreach (var bf in bigFiles) BigFiles.Add(new BigFileVM(bf, RecycleBigFile));

            Navigate(root);
            HasData = true;
        }
        catch (Exception ex)
        {
            if (_root != null)
            {
                HasData = true;
                if (_mapped != null) Select(_mapped);
            }
            _main.ShowToast("Could not map drive: " + ex.Message);
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async void RecycleBigFile(BigFileVM vm)
    {
        if (_main.IsDemo)
        {
            BigFiles.Remove(vm);
            _main.ShowToast($"Demo: Recycled {vm.Name}");
            return;
        }
        bool ok = await _main.ConfirmExternalAsync(
            "Move file to Recycle Bin?",
            $"Send {vm.Name} ({vm.SizeText}) to the Recycle Bin?\n\n{vm.Model.Path}",
            "Move to Bin");
        if (!ok) return;

        var res = await Task.Run(() => FileOps.Recycle(vm.Model.Path));
        if (res.Freed > 0 || !File.Exists(vm.Model.Path))
        {
            BigFiles.Remove(vm);
            _main.RefreshDrivesPublic();
            _main.ShowToast($"Moved {vm.Name} ({vm.SizeText}) to Recycle Bin.");
        }
        else
        {
            _main.ShowToast("Could not recycle file (it may be open or protected).");
        }
    }

    private async void RecycleFolder(SpaceRowVM row)
    {
        if (row.Node == null || _main.IsDemo) return;
        bool ok = await _main.ConfirmExternalAsync(
            "Move folder to Recycle Bin?",
            $"Send folder \"{row.Name}\" ({row.SizeText}) to the Recycle Bin?\n\n{row.Node.FullPath}",
            "Move Folder to Bin");
        if (!ok) return;

        var res = await Task.Run(() => FileOps.Recycle(row.Node.FullPath));
        if (res.Freed > 0 || !Directory.Exists(row.Node.FullPath))
        {
            Rows.Remove(row);
            _main.RefreshDrivesPublic();
            _main.ShowToast($"Moved {row.Name} ({row.SizeText}) to Recycle Bin.");
        }
        else
        {
            _main.ShowToast("Could not recycle folder (protected or in use).");
        }
    }

    private void Navigate(SpaceNode node)
    {
        _current = node;
        bool isRoot = node.Parent == null;
        long parentSize = isRoot ? node.Size + _unseen : node.Size;

        var rows = new List<SpaceRowVM>();
        foreach (var child in node.Children.Where(c => c.Size > 0).Take(80))
        {
            var target = child;
            rows.Add(SpaceRowVM.Folder(target, parentSize, () => Navigate(target), CopyPath, RecycleFolder));
        }

        if (node.FileBytes > 0)
        {
            string label = isRoot ? "Root System Files" : $"{node.FileCount:N0} files in this folder";
            rows.Add(SpaceRowVM.Files(label, node.FileBytes, parentSize, isRoot ? (_drive?.Root ?? node.FullPath) : node.FullPath, CopyPath));
        }

        if (isRoot && _unseen > 1_073_741_824L)
            rows.Add(SpaceRowVM.Locked("Protected Windows / System Areas", _unseen, parentSize));

        rows.Sort((a, b) => b.Size.CompareTo(a.Size));
        Rows.Clear();
        foreach (var r in rows) Rows.Add(r);

        TreemapNodes = node.Children.Where(c => c.Size > 0).OrderByDescending(c => c.Size).Take(18).ToList();

        var crumbs = new List<SpaceNode>();
        for (var cur = node; cur != null; cur = cur.Parent) crumbs.Insert(0, cur);
        Crumbs.Clear();
        for (int i = 0; i < crumbs.Count; i++)
        {
            var t = crumbs[i];
            Crumbs.Add(new CrumbVM(t.Name, i == 0, new RelayCommand(() => Navigate(t))));
        }

        CurrentSizeText = Format.Bytes(node.Size);
        Raise(nameof(CanGoUp));
    }
}

public sealed class DuplicateFileItemVM : ObservableObject
{
    private readonly DuplicateGroupVM _group;
    private bool _selected;

    public DuplicateFileEntry Model { get; }
    public string FileName => Model.FileName;
    public string Folder => Model.DirectoryPath;
    public string FullPath => Model.FullPath;
    public string ModifiedText => $"{Format.DateShort(Model.LastWriteTime)}";
    public bool IsOriginalBadge { get; }

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
                _group.OnSelectionChanged();
        }
    }

    public ICommand RevealCommand { get; }

    public DuplicateFileItemVM(DuplicateFileEntry model, DuplicateGroupVM group, bool isOriginal, bool selected)
    {
        Model = model;
        _group = group;
        IsOriginalBadge = isOriginal;
        _selected = selected;
        RevealCommand = new RelayCommand(() => Shell.Reveal(model.FullPath));
    }
}

public sealed class DuplicateGroupVM : ObservableObject
{
    private readonly DuplicateFinderVM _owner;
    public DuplicateGroup Model { get; }
    public ObservableCollection<DuplicateFileItemVM> Files { get; } = new();

    public string Title => Model.Files.FirstOrDefault()?.FileName ?? "Duplicates";
    public string SizeEachText => Format.Bytes(Model.FileSize);
    public string WastedText => $"{Format.Bytes(Model.WastedBytes)} recoverable";
    public string CountText => $"{Model.Files.Count} copies";

    public DuplicateGroupVM(DuplicateGroup model, DuplicateFinderVM owner)
    {
        Model = model;
        _owner = owner;
        for (int i = 0; i < model.Files.Count; i++)
        {
            bool keep = i == 0; // Keep oldest original by default
            Files.Add(new DuplicateFileItemVM(model.Files[i], this, keep, !keep));
        }
    }

    internal void OnSelectionChanged() => _owner.Recalc();
}

public sealed class DuplicateFinderVM : ObservableObject
{
    private readonly MainVM _main;
    private CancellationTokenSource? _cts;
    private bool _isScanning;
    private string _targetPath;
    private string _statusText = "Find exact byte-for-byte duplicate files using 3-stage SHA-256 verification.";

    public ObservableCollection<DuplicateGroupVM> Groups { get; } = new();

    public string TargetPath
    {
        get => _targetPath;
        set { if (Set(ref _targetPath, value)) Raise(nameof(TargetLabel)); }
    }

    public string TargetLabel => string.IsNullOrEmpty(_targetPath) ? "Choose folder" : _targetPath;
    public bool IsScanning { get => _isScanning; private set { if (Set(ref _isScanning, value)) { Raise(nameof(ShowEmpty)); ScanCommand.RaiseCanExecuteChanged(); } } }
    public bool HasResults => Groups.Count > 0;
    public bool ShowEmpty => !IsScanning && Groups.Count == 0;
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    public long SelectedBytes => Groups.SelectMany(g => g.Files).Where(f => f.IsSelected).Sum(f => f.Model.Size);
    public int SelectedCount => Groups.SelectMany(g => g.Files).Count(f => f.IsSelected);
    public string CleanButtonText => SelectedCount > 0
        ? $"Recycle {SelectedCount:N0} copies ({Format.Bytes(SelectedBytes)})"
        : "Select copies to recycle";

    public RelayCommand ScanCommand { get; }
    public ICommand PickFolderCommand { get; }
    public ICommand PresetDownloadsCommand { get; }
    public ICommand PresetDocumentsCommand { get; }
    public ICommand PresetPicturesCommand { get; }
    public ICommand PresetProfileCommand { get; }
    public ICommand RecycleSelectedCommand { get; }

    public DuplicateFinderVM(MainVM main)
    {
        _main = main;
        _targetPath = Env.Downloads;
        ScanCommand = new RelayCommand(() => _ = ScanAsync(), () => !IsScanning);
        PickFolderCommand = new RelayCommand(() =>
        {
            var dlg = new OpenFolderDialog { Title = "Select folder to scan for duplicate files", InitialDirectory = _targetPath };
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
                TargetPath = dlg.FolderName;
        });
        PresetDownloadsCommand = new RelayCommand(() => TargetPath = Env.Downloads);
        PresetDocumentsCommand = new RelayCommand(() => TargetPath = Env.Documents);
        PresetPicturesCommand = new RelayCommand(() => TargetPath = Env.Pictures);
        PresetProfileCommand = new RelayCommand(() => TargetPath = Env.UserProfile);
        RecycleSelectedCommand = new RelayCommand(() => _ = RecycleSelectedAsync());
    }

    internal void Recalc()
    {
        Raise(nameof(SelectedBytes));
        Raise(nameof(SelectedCount));
        Raise(nameof(CleanButtonText));
        Raise(nameof(HasResults));
        Raise(nameof(ShowEmpty));
    }

    private async Task ScanAsync()
    {
        if (IsScanning) return;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        IsScanning = true;
        Groups.Clear();
        Recalc();
        StatusText = $"Scanning {TargetPath}...";

        try
        {
            var progress = new Progress<(int Files, string Stage)>(p =>
                StatusText = $"{p.Stage} ({p.Files:N0} files checked)");

            var groups = await Task.Run(() =>
                DuplicateFinder.Scan(TargetPath, DuplicateFinder.DefaultMinBytes, progress, _cts.Token));

            foreach (var g in groups.Take(120))
                Groups.Add(new DuplicateGroupVM(g, this));

            long wasted = groups.Sum(g => g.WastedBytes);
            StatusText = groups.Count == 0
                ? "Zero duplicates found — your folder is completely deduplicated!"
                : $"Found {groups.Count:N0} duplicate sets ({Format.Bytes(wasted)} wasted).";
            Recalc();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Duplicate scan cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = "Scan error: " + ex.Message;
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async Task RecycleSelectedAsync()
    {
        var targets = Groups.SelectMany(g => g.Files).Where(f => f.IsSelected).ToList();
        if (targets.Count == 0) return;

        bool ok = await _main.ConfirmExternalAsync(
            "Recycle Duplicate Copies?",
            $"Move {targets.Count:N0} duplicate files ({Format.Bytes(SelectedBytes)}) safely to the Windows Recycle Bin? The oldest copy in each group stays untouched.",
            "Move Duplicates to Bin");
        if (!ok) return;

        long freed = 0;
        int removed = 0;
        await Task.Run(() =>
        {
            foreach (var f in targets)
            {
                var r = FileOps.Recycle(f.FullPath);
                if (r.Freed > 0 || !File.Exists(f.FullPath))
                {
                    freed += f.Model.Size;
                    removed++;
                }
            }
        });

        foreach (var group in Groups.ToList())
        {
            foreach (var item in group.Files.Where(f => !File.Exists(f.FullPath)).ToList())
                group.Files.Remove(item);
            if (group.Files.Count <= 1) Groups.Remove(group);
        }

        Recalc();
        _main.RefreshDrivesPublic();
        _main.ShowToast($"Recycled {removed:N0} duplicate files ({Format.Bytes(freed)} freed).");
    }
}
