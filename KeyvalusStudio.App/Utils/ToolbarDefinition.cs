namespace KeyvalusStudio.App.Utils;

/// <summary>A main window tool bar as the Customize dialog lists it.</summary>
public sealed record ToolbarDefinition(string Title, IReadOnlyList<ToolbarButtonDefinition> Buttons);

/// <summary>One tool bar button: its name, icon path (/Assets/Icons/X.svg) and shortcut, if any.</summary>
public sealed record ToolbarButtonDefinition(string Name, string Icon, string Gesture);
