using RemlexonStudio.Core.Enums;

namespace RemlexonStudio.Core.Configuration.Options;

public class MainWindowOptions : IOptions
{
    public const int DefaultExplorerWidth = 300;

    public const int DefaultOutputHeight = 230;
    public const int DefaultOutputWidth = 420;

    public int? X { get; set; }

    public int? Y { get; set; }

    public int Width { get; set; } = 1450;

    public int Height { get; set; } = 1060;

    /// <summary>Tool bars the user hid (by title: Standard, Server, Database).</summary>
    public List<string> HiddenToolbars { get; set; } = [];

    /// <summary>Tool bar buttons removed with Add or Remove Buttons, as "Toolbar/Button".</summary>
    public List<string> HiddenToolbarButtons { get; set; } = [];

    /// <summary>The tool bars' order after dragging them by their grips; empty keeps the default order.</summary>
    public List<string> ToolbarOrder { get; set; } = [];

    /// <summary>Server Explorer is docked on the right of the main window (else on the left, the default).</summary>
    public bool ExplorerOnRight { get; set; }

    /// <summary>Server Explorer's width, as the user left it with its splitter.</summary>
    public int ExplorerWidth { get; set; } = DefaultExplorerWidth;

    /// <summary>The side of the documents the bottom panel (Output, Consoles) docks on: Bottom by default.</summary>
    public DockSide OutputSide { get; set; } = DockSide.Bottom;

    /// <summary>The bottom panel's height while docked on the top or bottom.</summary>
    public int OutputHeight { get; set; } = DefaultOutputHeight;

    /// <summary>The bottom panel's width while docked on the left or right.</summary>
    public int OutputWidth { get; set; } = DefaultOutputWidth;

    public void Reset()
    {
        X = 0;
        Y = 0;
        Width = 1450;
        Height = 1060;
        HiddenToolbars = [];
        HiddenToolbarButtons = [];
        ToolbarOrder = [];
        ExplorerOnRight = false;
        ExplorerWidth = DefaultExplorerWidth;
        OutputSide = DockSide.Bottom;
        OutputHeight = DefaultOutputHeight;
        OutputWidth = DefaultOutputWidth;
    }
}
