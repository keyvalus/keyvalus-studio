using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>The Output window: one line per command Core ran, in Core's own fixed-column format.</summary>
public partial class OutputViewModel : PanelViewModel
{
    public override string Title => "Output";

    public override string Icon => Icons.Get("Output");

    private const int DefaultMaxLines = 1000;

    private int _maxLines = DefaultMaxLines;

    public ObservableCollection<string> Lines { get; } = [];

    /// <summary>Options > Output Max Lines Count (GeneralOptions.OutputLinesLength); the oldest lines go first.</summary>
    public int MaxLines
    {
        get => _maxLines;
        set => _maxLines = value > 0 ? value : DefaultMaxLines;
    }

    [ObservableProperty] private bool _wordWrap;

    /// <summary>Word Wrap on: the log's lines wrap at the window edge; off: they scroll sideways.</summary>
    public static readonly Avalonia.Data.Converters.IValueConverter WrapConverter =
        new Avalonia.Data.Converters.FuncValueConverter<bool, Avalonia.Media.TextWrapping>(
            wrap => wrap ? Avalonia.Media.TextWrapping.Wrap : Avalonia.Media.TextWrapping.NoWrap);

    /// <summary>Raised after a line was added, so the view can scroll to it.</summary>
    public event Action LineAdded;

    /// <summary>Core raises its log event on whatever thread ran the command.</summary>
    public void Add(Log log)
    {
        var line = log.ToString();

        Dispatcher.UIThread.Post(() =>
        {
            Lines.Add(line);

            while (Lines.Count > MaxLines)
            {
                Lines.RemoveAt(0);
            }

            LineAdded?.Invoke();
        });
    }

    [RelayCommand]
    private void ClearAll() => Lines.Clear();

    [RelayCommand]
    private void ToggleWordWrap() => WordWrap = !WordWrap;
}
