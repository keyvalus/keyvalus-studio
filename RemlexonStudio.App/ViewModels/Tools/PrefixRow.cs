using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.Models;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>One row of the By Prefix tree; its children are created when it is opened.</summary>
public sealed partial class PrefixRow : ObservableObject
{
    private readonly long _total;
    private bool _filled;

    [ObservableProperty] private bool _isExpanded;

    public PrefixNode Node { get; }

    public string Name { get; }

    public string Bytes => MemoryReport.FormatBytes(Node?.Bytes ?? 0);

    public int Share => MemoryAnalyzerViewModel.Share(Node?.Bytes ?? 0, _total);

    public long Keys => Node?.Keys ?? 0;

    public string Average => Node is { Keys: > 0 } n ? MemoryReport.FormatBytes(n.Bytes / n.Keys) : "";

    public long NoTtlKeys => Node?.NoTtlKeys ?? 0;

    public string Pattern => Node?.Pattern;

    public ObservableCollection<PrefixRow> Children { get; } = [];

    public PrefixRow(PrefixNode node, long total)
    {
        Node = node;
        _total = total;

        // A folder's pattern ends in "<separator>*", which tells which separator it was split on.
        Name = node.IsKeysBucket || node.IsOverflow || node.Pattern is not { Length: >= 2 } pattern
            ? node.Name
            : node.Name + pattern[^2];

        if (MemoryAnalyzerViewModel.VisibleChildren(node).Count > 0)
        {
            Children.Add(new PrefixRow());
        }
    }

    /// <summary>The "loading" placeholder that gives a closed row its expander.</summary>
    private PrefixRow()
    {
        Node = null;
        Name = "";
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (!value || _filled || Node is null)
        {
            return;
        }

        // Filled on first expand: a scan can produce thousands of prefixes.
        _filled = true;
        Children.Clear();

        foreach (var child in MemoryAnalyzerViewModel.VisibleChildren(Node))
        {
            Children.Add(new PrefixRow(child, _total));
        }
    }
}
