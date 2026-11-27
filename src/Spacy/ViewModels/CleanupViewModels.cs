using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using Spacy.Core;

namespace Spacy.ViewModels;

public sealed class ItemVM : ObservableObject
{
    private readonly CategoryVM _owner;
    private bool _selected;

    public CleanupItem Model { get; }
    public string Name => Model.Name;
    public string Detail => Model.Detail;
    public long Size => Model.Size;
    public string SizeText => Format.Bytes(Size);
    public string PrimaryPath => Model.Paths.FirstOrDefault() ?? "";
    public bool IsSteam => _owner.IsSteam;
    public bool Selectable => _owner.ItemsSelectable;
    public bool CanShowExplorer => !string.IsNullOrEmpty(PrimaryPath) && !PrimaryPath.StartsWith("shell:");

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
                _owner.OnItemChanged();
        }
    }

    public ICommand UninstallSteamCommand { get; }
    public ICommand RevealCommand { get; }

    public ItemVM(CleanupItem model, CategoryVM owner, bool selected)
    {
        Model = model;
        _owner = owner;
        _selected = selected;
        UninstallSteamCommand = new RelayCommand(() =>
        {
            if (!string.IsNullOrEmpty(model.AppId))
                Shell.Open("steam://uninstall/" + model.AppId);
        });
        RevealCommand = new RelayCommand(() =>
        {
            if (CanShowExplorer) Shell.Reveal(PrimaryPath);
        });
    }
}

public sealed class CategoryVM : ObservableObject
{
    private const int MaxVisible = 40;
    private readonly MainVM _owner;
    private bool _showAllItems;
    private bool _expanded;

    public CleanupCategory Model { get; }
    public ObservableCollection<ItemVM> Items { get; } = new();

    public IEnumerable<ItemVM> VisibleItems => _showAllItems ? Items : Items.Take(MaxVisible);
    public bool CanToggleItems => ShowItemList && Items.Count > MaxVisible;
    public string ToggleItemsText => _showAllItems ? "Show fewer" : $"Show {Items.Count - MaxVisible} more items";

    public string Title => Model.Title;
    public string Description => Model.Description;
    public string Glyph => Model.Glyph;
    public string? Note => Model.Note;
    public bool HasNote => !string.IsNullOrEmpty(Model.Note);
    public bool IsSafe => Model.Safety == Safety.Safe;
    public bool IsBlocked => Model.Blocked;
    public bool IsSteam => Model.Action == CleanAction.SteamUninstall;
    public bool IsSettings => Model.Action == CleanAction.OpenSettings;
    public bool IsHibernation => Model.Action == CleanAction.TurnOffHibernation;

    public bool CanSelect => !Model.Blocked && Model.Size > 0 && Model.Action is CleanAction.Delete or CleanAction.EmptyRecycleBin;
    public bool ItemsSelectable => CanSelect && Items.Count > 1;
    public bool ShowItemList => Model.ShowItems && Items.Count > 0;
    public bool HasDetails => ShowItemList || IsSettings || IsHibernation || IsBlocked;

    public long Size => Model.Size;
    public string SizeText => Model.Blocked ? "Locked" : Format.Bytes(Size);
    public string SafetyText => Model.Blocked ? "Admin Needed" : (IsSafe ? "Safe" : "Review");

    public Brush BadgeBg => ThemeManager.Brush(Model.Blocked ? "MutedSoftBrush" : (IsSafe ? "AccentSoftBrush" : "WarnSoftBrush"));
    public Brush BadgeFg => ThemeManager.Brush(Model.Blocked ? "MutedBrush" : (IsSafe ? "AccentBrush" : "WarnBrush"));
    public Brush TitleFg => ThemeManager.Brush(Model.Blocked ? "MutedBrush" : "TextBrush");
    public Brush GlyphFg => ThemeManager.Brush(Model.Blocked ? "MutedBrush" : (IsSafe ? "AccentBrush" : "WarnBrush"));

    public bool? IsSelected
    {
        get
        {
            if (!CanSelect) return false;
            int selected = Items.Count(i => i.IsSelected);
            if (selected == 0) return false;
            return selected == Items.Count ? true : null;
        }
        set
        {
            if (!CanSelect) return;
            bool check = value ?? true;
            foreach (var it in Items)
                it.IsSelected = check;
            Raise();
            Raise(nameof(SelectedSize));
            Raise(nameof(SelectedSizeText));
            _owner.Recalc();
        }
    }

    public long SelectedSize => CanSelect ? Items.Where(i => i.IsSelected).Sum(i => i.Size) : 0;
    public string SelectedSizeText => Format.Bytes(SelectedSize);

    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (Set(ref _expanded, value))
                Raise(nameof(ChevronGlyph));
        }
    }

    public string ChevronGlyph => _expanded ? "\uE70E" : "\uE70D";

    public ICommand ToggleExpandCommand { get; }
    public ICommand ToggleAllItemsCommand { get; }
    public ICommand OpenStorageSettingsCommand { get; }
    public ICommand TurnOffHibernationCommand { get; }
    public ICommand RestartAdminCommand { get; }

    public CategoryVM(CleanupCategory model, MainVM owner)
    {
        Model = model;
        _owner = owner;
        foreach (var item in model.Items)
            Items.Add(new ItemVM(item, this, CanSelect && model.SelectedByDefault));

        ToggleExpandCommand = new RelayCommand(() => { if (HasDetails) IsExpanded = !IsExpanded; });
        ToggleAllItemsCommand = new RelayCommand(() =>
        {
            _showAllItems = !_showAllItems;
            Raise(nameof(VisibleItems));
            Raise(nameof(ToggleItemsText));
        });
        OpenStorageSettingsCommand = new RelayCommand(() => Shell.Open("ms-settings:storagesense"));
        TurnOffHibernationCommand = new RelayCommand(() => _owner.TurnOffHibernationAsync(this));
        RestartAdminCommand = owner.RestartAdminCommand;
    }

    public IReadOnlyList<CleanupItem> SelectedItems() =>
        CanSelect ? Items.Where(i => i.IsSelected).Select(i => i.Model).ToList() : new List<CleanupItem>();

    internal void SetSelectedSilent(bool selected)
    {
        if (!CanSelect) return;
        foreach (var it in Items) it.IsSelected = selected;
        Raise(nameof(IsSelected));
        Raise(nameof(SelectedSize));
        Raise(nameof(SelectedSizeText));
    }

    internal void OnItemChanged()
    {
        Raise(nameof(IsSelected));
        Raise(nameof(SelectedSize));
        Raise(nameof(SelectedSizeText));
        _owner.Recalc();
    }
}
