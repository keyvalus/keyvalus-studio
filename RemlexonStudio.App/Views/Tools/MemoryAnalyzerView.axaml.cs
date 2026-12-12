using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using RemlexonStudio.App.ViewModels.Tools;

namespace RemlexonStudio.App.Views.Tools;

public partial class MemoryAnalyzerView : UserControl
{
    /// <summary>
    /// Widths of the By Prefix columns right of Prefix, taken from the header so every row's cells
    /// line up with it whatever the row's depth (the indent comes out of the Prefix column, as in
    /// tlPrefixes).
    /// </summary>
    public static readonly StyledProperty<double> MemoryWidthProperty = AvaloniaProperty.Register<MemoryAnalyzerView, double>(nameof(MemoryWidth));
    public static readonly StyledProperty<double> ShareWidthProperty = AvaloniaProperty.Register<MemoryAnalyzerView, double>(nameof(ShareWidth));
    public static readonly StyledProperty<double> KeysWidthProperty = AvaloniaProperty.Register<MemoryAnalyzerView, double>(nameof(KeysWidth));
    public static readonly StyledProperty<double> AverageWidthProperty = AvaloniaProperty.Register<MemoryAnalyzerView, double>(nameof(AverageWidth));
    public static readonly StyledProperty<double> NoTtlWidthProperty = AvaloniaProperty.Register<MemoryAnalyzerView, double>(nameof(NoTtlWidth));

    public double MemoryWidth
    {
        get => GetValue(MemoryWidthProperty);
        set => SetValue(MemoryWidthProperty, value);
    }

    public double ShareWidth
    {
        get => GetValue(ShareWidthProperty);
        set => SetValue(ShareWidthProperty, value);
    }

    public double KeysWidth
    {
        get => GetValue(KeysWidthProperty);
        set => SetValue(KeysWidthProperty, value);
    }

    public double AverageWidth
    {
        get => GetValue(AverageWidthProperty);
        set => SetValue(AverageWidthProperty, value);
    }

    public double NoTtlWidth
    {
        get => GetValue(NoTtlWidthProperty);
        set => SetValue(NoTtlWidthProperty, value);
    }

    public MemoryAnalyzerView()
    {
        InitializeComponent();
        PrefixHeader.SizeChanged += (_, _) => TakeColumnWidths();
    }

    private void TakeColumnWidths()
    {
        var columns = PrefixHeader.ColumnDefinitions;
        MemoryWidth = columns[1].ActualWidth;
        ShareWidth = columns[2].ActualWidth;
        KeysWidth = columns[3].ActualWidth;
        AverageWidth = columns[4].ActualWidth;
        NoTtlWidth = columns[5].ActualWidth;
    }

    /// <summary>Double-click on one of the biggest keys opens it.</summary>
    private void OnTopKeysDoubleTapped(object sender, TappedEventArgs e)
    {
        if (DataContext is MemoryAnalyzerViewModel vm && TopKeysGrid.SelectedItem is TopKeyRow row)
        {
            vm.OpenKeyCommand.Execute(row);
        }
    }
}
