using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using KeyvalusStudio.App.ViewModels.Tools;
using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.Views.Tools;

public partial class ServerInfoView : UserControl
{
    private ServerInfoViewModel _viewModel;

    /// <summary>Clients columns come from the row type's properties.</summary>
    private static readonly Dictionary<string, string> ColumnHeaders = new()
    {
        ["ClientType"] = "Type",
        ["AgeSeconds"] = "Age (s)",
        ["IdleSeconds"] = "Idle (s)",
        ["FlagsRaw"] = "Raw Flags",
        ["PatternSubscriptionCount"] = "Pattern Subs",
        ["SubscriptionCount"] = "Subscriptions",
        ["TransactionCommandLength"] = "MULTI Length",
    };

    private static readonly IValueConverter YesNo = new FuncValueConverter<bool, string>(value => value ? "Yes" : "No");

    public ServerInfoView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as ServerInfoViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            BuildInfoPages();
        }
    }

    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ServerInfoViewModel.InfoPages):
                BuildInfoPages();
                break;

            case nameof(ServerInfoViewModel.HasLatency) or nameof(ServerInfoViewModel.HasCallErrors):
                ShowCommandColumns();
                break;

            case nameof(ServerInfoViewModel.NodeChoices):
                ShowNodeColumns();
                break;
        }
    }

    /// <summary>The slow log's and the clients' Node column, on a cluster only.</summary>
    private void ShowNodeColumns()
    {
        var cluster = _viewModel?.HasNodeChoices == true;

        foreach (var column in SlowLogGrid.Columns.Concat(ClientsGrid.Columns).Where(c => c.Header as string == "Node"))
        {
            column.IsVisible = cluster;
        }
    }

    /// <summary>
    /// Statistics: the percentile columns only when the server reports them (Redis 7+), Rejected and Failed
    /// only on Redis 6.2+. Columns aren't in the visual tree, so they can't bind to the view model.
    /// </summary>
    private void ShowCommandColumns()
    {
        if (_viewModel is null)
        {
            return;
        }

        foreach (var column in CommandsGrid.Columns)
        {
            var header = column.Header as string ?? "";

            switch (header)
            {
                // p50, p99, p99.9
                case ['p', ..]:
                    column.IsVisible = _viewModel.HasLatency;
                    break;

                case "Rejected" or "Failed":
                    column.IsVisible = _viewModel.HasCallErrors;
                    break;
            }
        }
    }

    /// <summary>A tab per INFO section, before the fixed Command Stats tab; the selected page is kept on refresh.</summary>
    private void BuildInfoPages()
    {
        if (_viewModel is not { IsInfo: true } vm)
        {
            return;
        }

        var selected = InfoTabs.SelectedIndex;
        var commandStats = InfoTabs.Items.OfType<TabItem>().Last();

        InfoTabs.Items.Clear();

        foreach (var page in vm.InfoPages)
        {
            var grid = new DataGrid
            {
                IsReadOnly = true,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                CanUserSortColumns = true,
                ItemsSource = page.Items
            };

            grid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new Binding(nameof(InfoItem.Name)), Width = new DataGridLength(320) });
            grid.Columns.Add(new DataGridTextColumn { Header = "Value", Binding = new Binding(nameof(InfoItem.Value)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            InfoTabs.Items.Add(new TabItem { Header = page.Header, Content = grid });
        }

        InfoTabs.Items.Add(commandStats);
        InfoTabs.SelectedIndex = selected >= 0 && selected < InfoTabs.Items.Count ? selected : 0;
    }

    /// <summary>
    /// The auto-generated columns of Clients: headers in words ("IdleSeconds" reads "Idle (s)"),
    /// numbers at the right, Yes / No instead of check boxes. Every column shares the width, in proportion to its
    /// content, and never gets narrower than its header or its widest value (the grid scrolls instead).
    /// </summary>
    private void OnAutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        var type = Nullable.GetUnderlyingType(e.PropertyType) ?? e.PropertyType;

        if (type == typeof(bool))
        {
            e.Column = new DataGridTextColumn { Binding = new Binding(e.PropertyName) { Converter = YesNo } };
        }

        var header = ColumnHeaders.TryGetValue(e.PropertyName, out var name) ? name : SplitWords(e.PropertyName);
        e.Column.Header = header;
        e.Column.SortMemberPath = e.PropertyName;

        // Clients' node: only a cluster has more than one.
        if (e.PropertyName == nameof(KeyvalusStudio.Core.Models.Rows.ClientInfoRow.Node))
        {
            e.Column.IsVisible = _viewModel?.HasNodeChoices == true;
        }

        if (IsNumber(type))
        {
            e.Column.CellStyleClasses.Add("num");
        }

        var grid = sender as DataGrid;
        var width = TextWidth(grid, header);
        var property = grid?.ItemsSource?.Cast<object>().FirstOrDefault()?.GetType().GetProperty(e.PropertyName);

        if (property is not null)
        {
            // The first 200 rows are enough to size a column
            foreach (var row in grid.ItemsSource.Cast<object>().Take(200))
            {
                var value = property.GetValue(row);
                var text = value is bool flag ? (flag ? "Yes" : "No") : value?.ToString();
                width = Math.Max(width, TextWidth(grid, text));
            }
        }

        e.Column.MinWidth = width;
        e.Column.Width = new DataGridLength(width, DataGridLengthUnitType.Star);
    }

    /// <summary>A header or cell text at 12 px plus 8 px of room at both sides and the column line.</summary>
    private static double TextWidth(DataGrid grid, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        var text = new TextBlock { Text = value, FontSize = 12 };

        if (grid is not null)
        {
            text.FontFamily = grid.FontFamily;
        }

        text.Measure(Size.Infinity);
        return Math.Ceiling(text.DesiredSize.Width) + 18;
    }

    private static bool IsNumber(Type type)
    {
        return type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(uint) ||
               type == typeof(ulong) || type == typeof(double) || type == typeof(float) || type == typeof(decimal);
    }

    /// <summary>"PendingUnsentItems" → "Pending Unsent Items".</summary>
    private static string SplitWords(string name)
    {
        var text = new System.Text.StringBuilder(name.Length + 8);

        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                text.Append(' ');
            }

            text.Append(name[i]);
        }

        return text.ToString();
    }

    private void OnConfigDoubleTapped(object sender, TappedEventArgs e)
    {
        if (ConfigGrid.SelectedItem is InfoItem item)
        {
            _viewModel?.EditConfigCommand.Execute(item);
        }
    }
}
