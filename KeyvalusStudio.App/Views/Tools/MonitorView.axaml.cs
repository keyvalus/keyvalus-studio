using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using KeyvalusStudio.App.ViewModels.Tools;
using ScottPlot.Avalonia;
using SpColor = ScottPlot.Color;

namespace KeyvalusStudio.App.Views.Tools;

/// <summary>Draws the Monitor's charts (ScottPlot) from its view model on every sample and theme change.</summary>
public partial class MonitorView : UserControl
{
    /// <summary>The series colors: the app's red, then blue, green and yellow from the icon palette.</summary>
    private static readonly SpColor[] Palette =
    [
        SpColor.FromHex("#E5484D"), SpColor.FromHex("#3B8EEA"), SpColor.FromHex("#3DBE5C"), SpColor.FromHex("#E5A00D"),
        SpColor.FromHex("#9B6BDF"), SpColor.FromHex("#14A3A3"), SpColor.FromHex("#D9668C"), SpColor.FromHex("#7C8A99")
    ];

    private MonitorViewModel _viewModel;

    public MonitorView()
    {
        InitializeComponent();

        ActualThemeVariantChanged += (_, _) => Redraw();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.Updated -= Redraw;
        }

        _viewModel = DataContext as MonitorViewModel;

        if (_viewModel is not null)
        {
            _viewModel.Updated += Redraw;
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Redraw();
    }

    private SpColor Resource(string key, string fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? new SpColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A)
            : SpColor.FromHex(fallback);

    private void Redraw()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var seconds = vm.Interval;

        Draw(MemoryPlot, "Memory Usage, MB", "MB", vm.Memory.Select(kv => (kv.Key, kv.Value)), seconds, fill: true);
        Draw(KeysPlot, "Total Keys", "Keys", vm.Keys.Select(kv => (kv.Key, kv.Value)), seconds, fill: false);

        // The small charts: one per metric, in the order of vm.Metrics.
        var metricPlots = this.GetVisualDescendants().OfType<AvaPlot>().Where(p => Equals(p.Tag, "metric")).ToList();

        for (var i = 0; i < metricPlots.Count && i < vm.Metrics.Count; i++)
        {
            DrawSparkline(metricPlots[i], vm.Metrics[i].Values);
        }
    }

    private void Style(ScottPlot.Plot plot)
    {
        var background = Resource("PanelBackground", "#252526");
        var foreground = Resource("ConsoleOutputForeground", "#C6C6C6");
        var grid = Resource("PanelBorder", "#3F3F46");

        plot.FigureBackground.Color = background;
        plot.DataBackground.Color = background;
        plot.Axes.Color(foreground);
        plot.Grid.MajorLineColor = grid;
        plot.Legend.BackgroundColor = background;
        plot.Legend.FontColor = foreground;
        plot.Legend.OutlineColor = grid;
    }

    /// <summary>Lines over the last minute: x is seconds ago, so the newest value sits at 0 on the right.</summary>
    private void Draw(AvaPlot control, string title, string unit, IEnumerable<(string Name, List<double> Values)> series, int seconds, bool fill)
    {
        var plot = control.Plot;
        plot.Clear();
        Style(plot);

        var index = 0;

        foreach (var (name, values) in series)
        {
            if (values.Count == 0)
            {
                continue;
            }

            var xs = values.Select((_, i) => (double)-(values.Count - 1 - i) * seconds).ToArray();
            var line = plot.Add.Scatter(xs, values.ToArray(), Palette[index++ % Palette.Length]);

            line.LegendText = name;
            line.MarkerSize = 0;
            line.LineWidth = 2;

            if (fill)
            {
                line.FillY = true;
                line.FillYColor = line.Color.WithAlpha(0.12);
            }
        }

        plot.Title(title);
        plot.Axes.Title.Label.ForeColor = Resource("ConsoleOutputForeground", "#C6C6C6");
        plot.YLabel(unit);
        plot.XLabel("Seconds ago");
        plot.Axes.SetLimitsX(-(MonitorViewModel.HistoryLength - 1) * seconds, 0);
        plot.Axes.AutoScaleY();
        plot.Legend.IsVisible = index > 0;
        plot.Legend.Alignment = ScottPlot.Alignment.UpperLeft;

        control.Refresh();
    }

    /// <summary>A small filled line without axes: the shape of the last values.</summary>
    private void DrawSparkline(AvaPlot control, List<double> values)
    {
        var plot = control.Plot;
        plot.Clear();
        Style(plot);
        plot.Axes.Frameless();
        plot.HideGrid();

        if (values.Count > 0)
        {
            var line = plot.Add.Scatter(Enumerable.Range(0, values.Count).Select(i => (double)i).ToArray(), values.ToArray(), Palette[0]);
            line.MarkerSize = 0;
            line.LineWidth = 2;
            line.FillY = true;
            line.FillYColor = line.Color.WithAlpha(0.2);

            plot.Axes.SetLimitsX(0, Math.Max(1, MetricSeries.Length - 1));
            plot.Axes.AutoScaleY();

            if (values.Max() == values.Min())
            {
                plot.Axes.SetLimitsY(values[0] - 1, values[0] + 1);
            }
        }

        control.Refresh();
    }
}
