using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using RemlexonStudio.App.ViewModels.Tools;
using ScottPlot.Avalonia;
using SpColor = ScottPlot.Color;

namespace RemlexonStudio.App.Views.Tools;

/// <summary>Draws the Monitor's charts (ScottPlot) from its view model on every sample and theme change.</summary>
public partial class MonitorView : UserControl
{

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

    private SpColor Resource(string key, string fallback)
    {
        return this.TryFindResource(key, ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? new SpColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A)
            : SpColor.FromHex(fallback);
    }

    private static SpColor Hex(string color)
    {
        return SpColor.FromHex(color);
    }

    private void Redraw()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var seconds = vm.Interval;

        // Titles and legends are in the cards' headers (the view model's legend items carry the colors).
        Draw(MemoryPlot, seconds,
        [
            new("Used", vm.Memory["Used Memory"], Hex(MonitorViewModel.Red), Fill: true),
            new("RSS", vm.Memory["Used Memory RSS"], Hex(MonitorViewModel.Blue)),
            new("Peak", vm.Memory["Used Memory Peak"], Hex(MonitorViewModel.Amber), Dashed: true),
            new("Lua", vm.Memory["Used Memory Lua"], Hex(MonitorViewModel.Green))
        ]);

        // Commands/sec and network have their own tiles' bars; CPU is new information.
        Draw(CpuPlot, seconds,
        [
            new("User", vm.Cpu["User"], Hex(MonitorViewModel.Purple), Fill: true),
            new("System", vm.Cpu["System"], Hex(MonitorViewModel.Red), Fill: true)
        ]);

        var keyColors = vm.KeysLegend.ToDictionary(l => l.Name, l => Hex(l.Color));
        Draw(KeysPlot, seconds,
        [
            .. vm.Keys.Select(kv => new Series(kv.Key, kv.Value,
                keyColors.GetValueOrDefault(kv.Key, Hex(MonitorViewModel.Blue)), Fill: vm.Keys.Count == 1))
        ]);

        // The tiles' bars, in the order of vm.Metrics.
        var metricPlots = this.GetVisualDescendants().OfType<AvaPlot>().Where(p => Equals(p.Tag, "metric")).ToList();

        for (var i = 0; i < metricPlots.Count && i < vm.Metrics.Count; i++)
        {
            DrawBars(metricPlots[i], vm.Metrics[i]);
        }
    }

    private void Style(ScottPlot.Plot plot)
    {
        var background = Resource("EditorBackground", "#2C2C2C");
        var foreground = Resource("SubtleForeground", "#9D9D9D");
        var grid = Resource("LineBrush", "#3A3A3A");

        plot.FigureBackground.Color = background;
        plot.DataBackground.Color = background;
        plot.Axes.Color(foreground);
        plot.Axes.FrameColor(grid);
        plot.Grid.MajorLineColor = grid;
        plot.Legend.BackgroundColor = background;
        plot.Legend.FontColor = Resource("TabItemHeaderForegroundUnselected", "#E6E6E6");
        plot.Legend.OutlineColor = background;
    }

    /// <summary>Lines over the last minute: x is seconds ago, so the newest value sits at 0 on the right.</summary>
    private void Draw(AvaPlot control, int seconds, IReadOnlyList<Series> series)
    {
        var plot = control.Plot;
        plot.Clear();
        Style(plot);

        var longest = 0;

        foreach (var s in series)
        {
            if (s.Values.Count == 0)
            {
                continue;
            }

            var xs = s.Values.Select((_, i) => (double)-(s.Values.Count - 1 - i) * seconds).ToArray();
            var line = plot.Add.Scatter(xs, [.. s.Values], s.Color);

            line.LegendText = s.Name;
            line.MarkerSize = 0;
            line.LineWidth = 2;

            if (s.Dashed)
            {
                line.LinePattern = ScottPlot.LinePattern.Dashed;
            }

            if (s.Fill)
            {
                line.FillY = true;
                line.FillYColor = s.Color.WithAlpha(0.22);
            }

            longest = Math.Max(longest, s.Values.Count);
        }

        // Seconds ago, short: "60s" ... "now".
        plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic
        {
            LabelFormatter = x => Math.Abs(x) < 0.5 ? "now" : $"{-x:0}s"
        };

        // The window grows with the samples up to a minute, so the first ones don't sit in a corner.
        var span = Math.Clamp(longest - 1, 10, MonitorViewModel.HistoryLength - 1) * seconds;
        plot.Axes.SetLimitsX(-span, 0);
        plot.Axes.AutoScaleY();

        // Counts and rates start at 0.
        var limits = plot.Axes.GetLimits();
        plot.Axes.SetLimitsY(0, Math.Max(1, limits.Top * 1.1));

        plot.Legend.IsVisible = false;

        control.Refresh();
    }

    /// <summary>A tile's history: one bar per sample in the metric's color, the newest on the right.</summary>
    private void DrawBars(AvaPlot control, MetricSeries metric)
    {
        var plot = control.Plot;
        plot.Clear();
        Style(plot);
        plot.Axes.Frameless();
        plot.HideGrid();

        var values = metric.Values.Skip(Math.Max(0, metric.Values.Count - MetricSeries.Length)).ToList();
        var color = Hex(metric.Color);

        if (values.Count > 0)
        {
            // Bars fill from the right, so a new tab doesn't start with a gap on the right.
            var offset = MetricSeries.Length - values.Count;
            var bars = values.Select((v, i) => new ScottPlot.Bar
            {
                Position = offset + i,
                Value = v,
                FillColor = i == values.Count - 1 ? color : color.WithAlpha(0.55),
                LineWidth = 0,
                Size = 0.7
            }).ToList();

            plot.Add.Bars(bars);

            var max = values.Max();
            plot.Axes.SetLimitsX(-0.5, MetricSeries.Length - 0.5);
            plot.Axes.SetLimitsY(0, max <= 0 ? 1 : max * 1.1);
        }

        control.Refresh();
    }

    /// <summary>One line of a chart.</summary>
    private sealed record Series(string Name, IReadOnlyList<double> Values, SpColor Color, bool Fill = false, bool Dashed = false);
}
