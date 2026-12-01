using Avalonia;
using Avalonia.Media;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Enums;

namespace KeyvalusStudio.App.Utils;

/// <summary>
/// Options > Fonts: the Text Editor font (value editors, console, everything with the "mono" class)
/// and the Server Explorer font, as app resources the styles read with DynamicResource.
/// </summary>
public static class AppFonts
{
    public const string EditorFamily = "EditorFontFamily";
    public const string EditorSize = "EditorFontSize";
    public const string ExplorerFamily = "ExplorerFontFamily";
    public const string ExplorerSize = "ExplorerFontSize";

    /// <summary>Applies the fonts in the settings (sizes in points).</summary>
    public static void Apply()
    {
        if (Application.Current is not { } app || Config.Settings?.Fonts?.Fonts is not { } fonts)
        {
            return;
        }

        if (fonts.TryGetValue(Component.TextEditor, out var editor))
        {
            app.Resources[EditorFamily] = new FontFamily($"{editor.Name}, Cascadia Mono, Consolas, monospace");
            app.Resources[EditorSize] = PointsToPixels(editor.Size);
        }

        if (fonts.TryGetValue(Component.ServerExplorer, out var explorer))
        {
            app.Resources[ExplorerFamily] = new FontFamily($"{explorer.Name}, Segoe UI, Inter");
            app.Resources[ExplorerSize] = PointsToPixels(explorer.Size);
        }
    }

    /// <summary>Saved font sizes are points; Avalonia's are device-independent pixels (1/96 inch).</summary>
    public static double PointsToPixels(float points) => Math.Round(points * 96 / 72, 1);
}
