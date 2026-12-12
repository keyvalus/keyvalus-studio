using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using RemlexonStudio.App.Services;
using RemlexonStudio.App.Utils;
using RemlexonStudio.App.ViewModels.Dialogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Enums;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>
/// Options, a document tab: Environment (General, Categories,
/// Fonts, Product Update), Server Explorer and Connection defaults, with a search over the page
/// names. The theme and fonts apply as they are picked; everything else when the tab closes (or the
/// app does).
/// </summary>
public sealed partial class OptionsViewModel : DocumentViewModel
{
    private readonly MainWindowViewModel _shell;
    private bool _applied;

    // Environment > General
    [ObservableProperty] private ComboItem _startWindowOption;
    [ObservableProperty] private decimal? _loadKeysPageSize;
    [ObservableProperty] private decimal? _deleteKeysPageSize;
    [ObservableProperty] private decimal? _outputLinesLength;
    [ObservableProperty] private decimal? _monitorRefreshInterval;
    [ObservableProperty] private bool _closeDialog;
    [ObservableProperty] private ComboItem _theme;

    // Fonts
    [ObservableProperty] private ComboItem _fontComponent;
    [ObservableProperty] private string _fontName;
    [ObservableProperty] private string _fontSize;

    // Product Update
    [ObservableProperty] private bool _checkUpdateOnStartup;

    // Server Explorer
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatabaseNameSample))]
    private string _databaseName;

    [ObservableProperty] private ComboItem _keyNameStyle;
    [ObservableProperty] private decimal? _databaseDiscoveryLimit;

    // Connection
    [ObservableProperty] private decimal? _connectionTimeOut;
    [ObservableProperty] private decimal? _executionTimeOut;
    [ObservableProperty] private string _filterPattern;
    [ObservableProperty] private string _namespaceSeparator;

    [ObservableProperty] private OptionsPage _selectedPage;

    /// <summary>What the tree has selected: a page, or a group, which shows its first page.</summary>
    [ObservableProperty] private object _selectedItem;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private CategoryRow _selectedCategory;

    [ObservableProperty] private IReadOnlyList<OptionsGroup> _groups;

    public override string Title => "Options";

    public override string Icon => Icons.Get("Options");

    public IReadOnlyList<ComboItem> StartWindowOptions { get; } =
        [new((int)RemlexonStudio.Core.Enums.StartWindowOption.Show, "Show Start Window"), new((int)RemlexonStudio.Core.Enums.StartWindowOption.Hide, "Show Empty Environment")];

    public IReadOnlyList<ComboItem> Themes { get; } =
        [new((int)RemlexonStudio.Core.Enums.Theme.Light, "Light"), new((int)RemlexonStudio.Core.Enums.Theme.Dark, "Dark"), new((int)RemlexonStudio.Core.Enums.Theme.System, "Use system settings")];

    public IReadOnlyList<ComboItem> KeyNameStyles { get; } =
        [new((int)RemlexonStudio.Core.Enums.KeyNameStyle.ShortName, "Short Name"), new((int)RemlexonStudio.Core.Enums.KeyNameStyle.FullName, "Full Name")];

    public IReadOnlyList<ComboItem> FontComponents { get; } =
        [new((int)Component.ServerExplorer, "Server Explorer"), new((int)Component.TextEditor, "Text Editor")];

    /// <summary>The installed fonts, plus the bundled Inter (the default off Windows).</summary>
    public IReadOnlyList<string> FontNames { get; } =
        [.. FontManager.Current.SystemFonts.Select(f => f.Name).Append("Inter").Distinct().Order()];

    public IReadOnlyList<string> FontSizes { get; } = [.. Enumerable.Range(8, 17).Select(i => i.ToString())];

    /// <summary>
    /// The shapes a category can have, in CategoryShape order. Static, so the grid's Shape combos have their
    /// items when their SelectedIndex binding arrives: through a $parent binding they came later, and the
    /// index set on the empty combo fell back to -1 (no shape shown).
    /// </summary>
    public static IReadOnlyList<Geometry> Shapes { get; } =
        [.. Enumerable.Range(0, 4).Select(i => Icons.CategoryShape((CategoryShape)i))];

    public ObservableCollection<CategoryRow> Categories { get; } = [];

    public string DatabaseNameSample => $"{DatabaseName}0";

    public FontFamily SampleFont =>
        new(AppFonts.Resolve(FontName ?? Core.Configuration.Options.FontOptions.DefaultUIFont,
            mono: FontComponent?.Id == (int)Component.TextEditor));

    public double SampleSize =>
        float.TryParse(FontSize, CultureInfo.InvariantCulture, out var size)
            ? AppFonts.PointsToPixels(size)
            : 12;

    public bool IsGeneral => SelectedPage?.Key == "general";

    public bool IsCategories => SelectedPage?.Key == "categories";

    public bool IsFonts => SelectedPage?.Key == "fonts";

    public bool IsUpdate => SelectedPage?.Key == "update";

    public bool IsExplorer => SelectedPage?.Key == "explorer";

    public bool IsConnection => SelectedPage?.Key == "connection";

    private IReadOnlyList<OptionsGroup> AllGroups { get; }

    public OptionsViewModel(MainWindowViewModel shell)
    {
        _shell = shell;
        var s = Config.Settings;

        AllGroups =
        [
            new("Environment", [new("Environment", "General", "general"), new("Environment", "Categories", "categories"),
                new("Environment", "Fonts", "fonts"), new("Environment", "Product Update", "update")]),
            new("Server Explorer", [new("Server Explorer", "General", "explorer")]),
            new("Connection", [new("Connection", "General", "connection")])
        ];
        Groups = AllGroups;
        _selectedPage = AllGroups[0].Pages[0];
        // The tree shows it selected: Options opens on Environment > General.
        _selectedItem = _selectedPage;

        _startWindowOption = StartWindowOptions.FirstOrDefault(o => o.Id == s.General.StartWindowOption) ?? StartWindowOptions[0];
        _loadKeysPageSize = s.General.LoadKeysPageSize;
        _deleteKeysPageSize = s.General.DeleteKeysPageSize;
        _outputLinesLength = s.General.OutputLinesLength;
        _monitorRefreshInterval = s.General.MonitorRefreshInterval;
        _closeDialog = s.General.CloseDialog;
        _theme = Themes.FirstOrDefault(t => t.Id == s.General.ThemeId) ?? Themes[^1];

        _checkUpdateOnStartup = s.ProductUpdate.CheckUpdateOnStartup;

        _databaseName = s.ServerExplorerGeneral.DatabaseName;
        _keyNameStyle = KeyNameStyles.FirstOrDefault(k => k.Id == s.ServerExplorerGeneral.KeyNameStyle) ?? KeyNameStyles[0];
        _databaseDiscoveryLimit = s.ServerExplorerGeneral.DatabaseDiscoveryLimit;

        _connectionTimeOut = s.ConnectionGeneral.ConnectionTimeOut;
        _executionTimeOut = s.ConnectionGeneral.ExecutionTimeOut;
        _filterPattern = s.ConnectionGeneral.FilterPattern;
        _namespaceSeparator = s.ConnectionGeneral.NamespaceSeparator;

        foreach (var c in s.Category.Categories)
        {
            Categories.Add(new CategoryRow { Id = c.Id, Name = c.Name, Shape = CategoryRow.ValidShape(c.Shape), Color = $"#{c.Color.R:X2}{c.Color.G:X2}{c.Color.B:X2}" });
        }

        _fontComponent = FontComponents[0];
        ShowFont();
    }

    partial void OnSelectedItemChanged(object value)
    {
        if ((value as OptionsPage ?? (value as OptionsGroup)?.Pages.FirstOrDefault()) is { } page)
        {
            SelectedPage = page;
        }
    }

    partial void OnSelectedPageChanged(OptionsPage value)
    {
        foreach (var name in new[] { nameof(IsGeneral), nameof(IsCategories), nameof(IsFonts), nameof(IsUpdate), nameof(IsExplorer), nameof(IsConnection) })
        {
            OnPropertyChanged(name);
        }
    }

    /// <summary>The search box keeps the pages whose name or group contains the text.</summary>
    partial void OnSearchChanged(string value)
    {
        Groups = string.IsNullOrWhiteSpace(value)
            ? AllGroups
            :
            [
                .. AllGroups.Select(g => g with
                    {
                        Pages = g.Name.Contains(value, StringComparison.OrdinalIgnoreCase)
                            ? g.Pages
                            : [.. g.Pages.Where(p => p.Name.Contains(value, StringComparison.OrdinalIgnoreCase))]
                    })
                    .Where(g => g.Pages.Count > 0)
            ];
    }

    /// <summary>The theme applies as soon as it is picked.</summary>
    partial void OnThemeChanged(ComboItem value)
    {
        _shell.Theme = (Theme)value.Id;
    }

    #region Fonts

    partial void OnFontComponentChanged(ComboItem value)
    {
        ShowFont();
    }

    private void ShowFont()
    {
        if (Config.Settings?.Fonts.Fonts.TryGetValue((Component)FontComponent.Id, out var font) == true)
        {
            FontName = font.Name;
            FontSize = ((int)font.Size).ToString();
        }
    }

    partial void OnFontNameChanged(string value)
    {
        StoreFont();
    }

    partial void OnFontSizeChanged(string value)
    {
        StoreFont();
    }

    /// <summary>
    /// The font is kept per component as it is picked and applied at once, as the
    /// theme is: open key documents, consoles and the Server Explorer change while Options stays open.
    /// </summary>
    private void StoreFont()
    {
        OnPropertyChanged(nameof(SampleFont));
        OnPropertyChanged(nameof(SampleSize));

        if (FontName is { } name && float.TryParse(FontSize, CultureInfo.InvariantCulture, out var size) &&
            Config.Settings?.Fonts.Fonts.TryGetValue((Component)FontComponent.Id, out var font) == true)
        {
            font.Name = name;
            font.Size = size;
            AppFonts.Apply();
        }
    }

    [RelayCommand]
    private void UseDefaultFont()
    {
        if (Config.Settings?.Fonts.DefaultFonts.TryGetValue((Component)FontComponent.Id, out var font) == true)
        {
            FontName = font.Name;
            FontSize = ((int)font.Size).ToString();
        }
    }

    #endregion

    #region Categories

    [RelayCommand]
    private void AddCategory()
    {
        var row = new CategoryRow();
        Categories.Add(row);
        SelectedCategory = row;
    }

    [RelayCommand]
    private async Task RemoveCategory()
    {
        if (SelectedCategory is { } row &&
            await _shell.Dialogs.MessageAsync("Are you sure you want delete this category?", MessageBoxKind.Question, MessageBoxButtons.YesNo) == MessageBoxResult.Yes)
        {
            Categories.Remove(row);
        }
    }

    /// <summary>A click on a category's color opens Choose Color with that color; OK keeps the new one.</summary>
    [RelayCommand]
    private async Task ChooseCategoryColor(CategoryRow row)
    {
        if (row is null)
        {
            return;
        }

        SelectedCategory = row;
        var current = Color.TryParse(row.Color, out var c) ? c : Colors.Aqua;
        var dialog = new ColorDialogViewModel(current);

        // The non-generic overload: OK / Cancel as a bool (the generic one would turn Cancel into a
        // default, transparent black color).
        if (await _shell.Dialogs.ShowAsync((DialogViewModel)dialog))
        {
            row.Color = $"#{dialog.Result.R:X2}{dialog.Result.G:X2}{dialog.Result.B:X2}";
        }
    }

    #endregion

    /// <summary>Writes the pages into the settings and applies them. Saved to disk on exit.</summary>
    public void Apply()
    {
        if (Config.Settings is not { } s)
        {
            return;
        }

        s.General.StartWindowOption = StartWindowOption.Id;
        s.General.LoadKeysPageSize = (int)(LoadKeysPageSize ?? s.General.LoadKeysPageSize);
        s.General.DeleteKeysPageSize = (int)(DeleteKeysPageSize ?? s.General.DeleteKeysPageSize);
        s.General.OutputLinesLength = (int)(OutputLinesLength ?? s.General.OutputLinesLength);
        s.General.MonitorRefreshInterval = (int)(MonitorRefreshInterval ?? s.General.MonitorRefreshInterval);
        s.General.CloseDialog = CloseDialog;

        s.ProductUpdate.CheckUpdateOnStartup = CheckUpdateOnStartup;

        s.ServerExplorerGeneral.DatabaseName = DatabaseName;
        s.ServerExplorerGeneral.KeyNameStyle = KeyNameStyle.Id;
        s.ServerExplorerGeneral.DatabaseDiscoveryLimit = (int)(DatabaseDiscoveryLimit ?? s.ServerExplorerGeneral.DatabaseDiscoveryLimit);

        s.ConnectionGeneral.ConnectionTimeOut = (int)(ConnectionTimeOut ?? s.ConnectionGeneral.ConnectionTimeOut);
        s.ConnectionGeneral.ExecutionTimeOut = (int)(ExecutionTimeOut ?? s.ConnectionGeneral.ExecutionTimeOut);
        s.ConnectionGeneral.FilterPattern = FilterPattern;
        s.ConnectionGeneral.NamespaceSeparator = NamespaceSeparator;

        s.Category.Categories.Clear();

        foreach (var row in Categories)
        {
            var color = Color.TryParse(row.Color, out var c) ? System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B) : System.Drawing.Color.Aqua;
            s.Category.Categories.Add(new CategoryModel { Id = row.Id, Name = row.Name, Shape = CategoryRow.ValidShape(row.Shape), Color = color });
        }

        // What the open windows show from these settings.
        _shell.Output.MaxLines = s.General.OutputLinesLength;
        _shell.Explorer.ApplyCategories();
        foreach (var document in _shell.Documents)
        {
            document.RefreshCategory();
        }
        foreach (var panel in _shell.Panels)
        {
            panel.RefreshCategory();
        }
        AppFonts.Apply();

        _applied = true;
    }

    /// <summary>Closing the tab applies it, once.</summary>
    public override void OnClosed()
    {
        if (!_applied)
        {
            Apply();
        }
    }
}
