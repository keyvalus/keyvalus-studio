using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using SvgIcon = Avalonia.Svg.Skia.Svg;
using Avalonia.VisualTree;
using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Enums;

namespace KeyvalusStudio.App.Utils;

/// <summary>
/// Applies the Light / Dark / Use system settings choice (GeneralOptions.ThemeId). The colors
/// themselves are in Themes/Colors.axaml.
/// </summary>
public static class AppTheme
{
    private static bool _tracking;

    /// <summary>The palette each menu icon was last shown with.</summary>
    private static readonly ConditionalWeakTable<SvgIcon, string> ShownCss = new();

    public static Theme Current =>
        Config.Settings is { } settings && Enum.IsDefined((Theme)settings.General.ThemeId)
            ? (Theme)settings.General.ThemeId
            : Theme.System;

    /// <summary>The icon colors the Svg style binds to (see <see cref="IconPalettes"/>).</summary>
    public static IconPalettes Icons { get; } = new();

    /// <summary>Applies the theme from the loaded settings.</summary>
    public static void ApplyFromSettings()
    {
        Apply(Current);
    }

    /// <summary>Switches the theme and records it in the settings (in memory; saving is up to <see cref="Config.Save"/>).</summary>
    public static void Set(Theme theme)
    {
        if (Config.Settings is not null)
        {
            Config.SetTheme(theme);
        }

        Apply(theme);
    }

    /// <summary>Keeps <see cref="Icons"/> in step with the app's theme.</summary>
    public static void TrackIconPalettes(Application app)
    {
        if (!_tracking)
        {
            _tracking = true;
            app.ActualThemeVariantChanged += (_, _) => SyncIconPalettes(app);
            Control.LoadedEvent.AddClassHandler<SvgIcon>(RedrawMenuIcon);
        }

        SyncIconPalettes(app);
    }

    private static void Apply(Theme theme)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        TrackIconPalettes(app);

        // ThemeVariant.Default follows the OS, which is what "Use system settings" means.
        app.RequestedThemeVariant = theme switch
        {
            Theme.Light => ThemeVariant.Light,
            Theme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };

        SyncIconPalettes(app);
    }

    /// <summary>
    /// A menu's icons sit in a popup that is out of the tree while the menu is closed; on Windows a
    /// palette change in that time reaches the CSS property but not the picture, so the icon came
    /// back in the other theme's colors. Each time a menu icon is shown with a palette it was not
    /// last shown with, its picture is rebuilt.
    /// </summary>
    private static void RedrawMenuIcon(SvgIcon svg, RoutedEventArgs e)
    {
        if (svg.FindAncestorOfType<MenuItem>() is null || SvgIcon.GetCss(svg) is not { } css)
        {
            return;
        }

        if (ShownCss.TryGetValue(svg, out var shown) && shown == css)
        {
            return;
        }

        ShownCss.AddOrUpdate(svg, css);
        var path = svg.Path;
        svg.Path = null;
        svg.Path = path;
    }

    /// <summary>Takes the current theme's ThemeIconPalette / ThemeDisabledIconPalette / ThemeSubtleIconPalette from Themes/Colors.axaml.</summary>
    private static void SyncIconPalettes(Application app)
    {
        var variant = app.ActualThemeVariant;
        if (app.TryGetResource("ThemeIconPalette", variant, out var css) && css is string normal)
        {
            Icons.Css = normal;
        }

        if (app.TryGetResource("ThemeDisabledIconPalette", variant, out css) && css is string disabled)
        {
            Icons.DisabledCss = disabled;
        }

        if (app.TryGetResource("ThemeSubtleIconPalette", variant, out css) && css is string subtle)
        {
            Icons.SubtleCss = subtle;
        }
    }
}
