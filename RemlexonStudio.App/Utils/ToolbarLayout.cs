using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Configuration.Options;

namespace RemlexonStudio.App.Utils;

/// <summary>
/// What the user changed on the main window's tool bars: hidden tool bars, buttons removed with
/// Add or Remove Buttons and the tool bars' order. Kept in Settings.MainWindow, which is saved on exit.
/// </summary>
public static class ToolbarLayout
{
    /// <summary>Before the settings load (or when they could not be), changes last only until the app closes.</summary>
    private static readonly MainWindowOptions Unsaved = new();

    /// <summary>Raised after any change; the tool bars show or hide their buttons again.</summary>
    public static event Action Changed;

    /// <summary>Customize... was chosen in a tool bar menu; the main window opens the dialog.</summary>
    public static event Action CustomizeRequested;

    /// <summary>
    /// The settings were replaced (Import) or reset: the main window puts the tool bars back in the saved
    /// order (the default one when there is none) and shows their buttons as the new settings say.
    /// </summary>
    public static event Action Reloaded;

    public static IReadOnlyList<string> Order => Options.ToolbarOrder;

    private static MainWindowOptions Options => Complete(Config.Settings?.MainWindow ?? Unsaved);

    /// <summary>Call after the settings were imported or reset.</summary>
    public static void Reload()
    {
        Changed?.Invoke();
        Reloaded?.Invoke();
    }

    public static bool IsToolbarVisible(string toolbar)
    {
        return !Options.HiddenToolbars.Contains(toolbar);
    }

    public static void SetToolbarVisible(string toolbar, bool visible)
    {
        Set(Options.HiddenToolbars, toolbar, !visible);
    }

    public static bool IsButtonVisible(string toolbar, string button)
    {
        return !Options.HiddenToolbarButtons.Contains(Key(toolbar, button));
    }

    public static void SetButtonVisible(string toolbar, string button, bool visible)
    {
        Set(Options.HiddenToolbarButtons, Key(toolbar, button), !visible);
    }

    /// <summary>Reset Toolbar: every button of the tool bar shows again.</summary>
    public static void ResetToolbar(string toolbar)
    {
        Options.HiddenToolbarButtons.RemoveAll(k => k.StartsWith(toolbar + "/", StringComparison.Ordinal));
        Changed?.Invoke();
    }

    public static void SetOrder(IEnumerable<string> toolbars)
    {
        Options.ToolbarOrder = [.. toolbars];
    }

    public static void RequestCustomize()
    {
        CustomizeRequested?.Invoke();
    }

    /// <summary>Fills in the lists that older settings files don't have.</summary>
    private static MainWindowOptions Complete(MainWindowOptions options)
    {
        options.HiddenToolbars ??= [];
        options.HiddenToolbarButtons ??= [];
        options.ToolbarOrder ??= [];
        return options;
    }

    private static string Key(string toolbar, string button)
    {
        return $"{toolbar}/{button}";
    }

    private static void Set(List<string> hidden, string key, bool hide)
    {
        if (hide == hidden.Contains(key))
        {
            return;
        }

        if (hide)
        {
            hidden.Add(key);
        }
        else
        {
            hidden.Remove(key);
        }

        Changed?.Invoke();
    }
}
