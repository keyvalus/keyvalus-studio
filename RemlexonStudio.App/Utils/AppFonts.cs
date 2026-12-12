using Avalonia;
using Avalonia.Media;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Configuration.Options;
using RemlexonStudio.Core.Enums;

namespace RemlexonStudio.App.Utils;

/// <summary>
/// Options > Fonts: the Text Editor font (value editors, console, everything with the "mono" class)
/// and the Server Explorer font, as app resources the styles read with DynamicResource.
/// </summary>
public static class AppFonts
{
    /// <summary>The Inter the app bundles (Program: WithInterFont), not one looked up on the system.</summary>
    private const string BundledInter = "fonts:Inter#Inter";

    public const string EditorFamily = "EditorFontFamily";
    public const string EditorSize = "EditorFontSize";
    public const string ExplorerFamily = "ExplorerFontFamily";
    public const string ExplorerSize = "ExplorerFontSize";

    /// <summary>Applies the fonts in the settings (sizes in points).</summary>
    public static void Apply()
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        // Linux's font matching (fontconfig) never reports a font missing: it substitutes its closest
        // match, so "Segoe UI, Inter" came out as DejaVu Sans and the fallback list never got to Inter.
        // Off Windows the UI font is the bundled Inter, named directly.
        if (!OperatingSystem.IsWindows())
        {
            var inter = new FontFamily(BundledInter);
            app.Resources["AppFontFamily"] = inter;
            app.Resources["ContentControlThemeFontFamily"] = inter;
            app.Resources[ExplorerFamily] = inter;
        }

        if (Config.Settings?.Fonts?.Fonts is not { } fonts)
        {
            return;
        }

        if (fonts.TryGetValue(Component.TextEditor, out var editor))
        {
            app.Resources[EditorFamily] = new FontFamily($"{Resolve(editor.Name, mono: true)}, Cascadia Mono, Consolas, DejaVu Sans Mono, monospace");
            app.Resources[EditorSize] = PointsToPixels(editor.Size);
        }

        if (fonts.TryGetValue(Component.ServerExplorer, out var explorer))
        {
            app.Resources[ExplorerFamily] = new FontFamily($"{Resolve(explorer.Name, mono: false)}, Segoe UI, Inter");
            app.Resources[ExplorerSize] = PointsToPixels(explorer.Size);
        }
    }

    /// <summary>
    /// A font name from the settings as a family to ask for. Off Windows: Inter is the bundled one, and
    /// Windows' own fonts (settings copied from Windows) become this system's defaults instead of
    /// fontconfig's substitute, which for Consolas would not even be monospaced.
    /// </summary>
    public static string Resolve(string name, bool mono)
    {
        if (OperatingSystem.IsWindows())
        {
            return name;
        }

        if (name is "Segoe UI" or "Consolas")
        {
            name = mono ? FontOptions.DefaultMonoFont : FontOptions.DefaultUIFont;
        }

        return name == "Inter" ? BundledInter : name;
    }

    /// <summary>Saved font sizes are points; Avalonia's are device-independent pixels (1/96 inch).</summary>
    public static double PointsToPixels(float points)
    {
        return Math.Round(points * 96 / 72, 1);
    }
}
