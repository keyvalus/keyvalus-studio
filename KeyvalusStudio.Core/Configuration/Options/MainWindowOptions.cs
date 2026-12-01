namespace KeyvalusStudio.Core.Configuration.Options;

public class MainWindowOptions : IOptions
{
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

    public void Reset()
    {
        X = 0;
        Y = 0;
        Width = 1450;
        Height = 1060;
        HiddenToolbars = [];
        HiddenToolbarButtons = [];
        ToolbarOrder = [];
    }
}
