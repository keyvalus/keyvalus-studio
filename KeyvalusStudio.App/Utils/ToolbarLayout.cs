using KeyvalusStudio.Core.Configuration;
using KeyvalusStudio.Core.Configuration.Options;

namespace KeyvalusStudio.App.Utils;

/// <summary>
/// What the user changed on the main window's tool bars: hidden tool bars, buttons removed with
/// Add or Remove Buttons and the tool bars' order. Kept in Settings.MainWindow, which is saved on exit.
/// </summary>
public static class ToolbarLayout
{
    // Before the settings load (or when they could not be), changes last only until the app closes.
    private static readonly MainWindowOptions Fallback = new();

    /// <summary>Raised after any change; the tool bars show or hide their buttons again.</summary>
    public static event Action Changed;

    /// <summary>Customize... was chosen in a tool bar menu; the main window opens the dialog.</summary>
    public static event Action CustomizeRequested;

    /// <summary>
    /// The settings were replaced (Import) or reset: the main window puts the tool bars back in the saved
    /// order (the default one when there is none) and shows their buttons as the new settings say.
    /// </summary>
    public static event Action Reloaded;

    /// <summary>Call after the settings were imported or reset.</summary>
    public static void Reload()
    {
        Changed?.Invoke();
        Reloaded?.Invoke();
    }

    private static MainWindowOptions Options
    {
        get
        {
            var options = Config.Settings?.MainWindow ?? Fallback;
            options.HiddenToolbars ??= [];
            options.HiddenToolbarButtons ??= [];
            options.ToolbarOrder ??= [];
            return options;
        }
    }

    public static IReadOnlyList<string> Order => Options.ToolbarOrder;

    public static bool IsToolbarVisible(string toolbar) => !Options.HiddenToolbars.Contains(toolbar);

    public static void SetToolbarVisible(string toolbar, bool visible) => Set(Options.HiddenToolbars, toolbar, !visible);

    public static bool IsButtonVisible(string toolbar, string button) => !Options.HiddenToolbarButtons.Contains(Key(toolbar, button));

    public static void SetButtonVisible(string toolbar, string button, bool visible) =>
        Set(Options.HiddenToolbarButtons, Key(toolbar, button), !visible);

    /// <summary>Reset Toolbar: every button of the tool bar shows again.</summary>
    public static void ResetToolbar(string toolbar)
    {
        Options.HiddenToolbarButtons.RemoveAll(k => k.StartsWith(toolbar + "/", StringComparison.Ordinal));
        Changed?.Invoke();
    }

    public static void SetOrder(IEnumerable<string> toolbars)
    {
        Options.ToolbarOrder = toolbars.ToList();
    }

    public static void RequestCustomize() => CustomizeRequested?.Invoke();

    private static string Key(string toolbar, string button) => $"{toolbar}/{button}";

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
