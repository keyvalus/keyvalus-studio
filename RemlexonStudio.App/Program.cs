using Avalonia;
using Velopack;

namespace RemlexonStudio.App;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // First: handles the installer and updater hooks (install, update, uninstall), which exit
        // before any window opens. A no-op when the app runs from a build folder.
        VelopackApp.Build().Run();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            // Linux: windows that extend into the title bar (the main window's menu row, the dialogs)
            // get Avalonia's own title bar, caption buttons and resize borders, as on Windows,
            // instead of the window manager's bar above them. Experimental in Avalonia 12 (AVALONIA_X11_CSD):
            // recheck when updating Avalonia.
            // Under WSL (WSLg), menus and drop-downs are drawn inside the window: when a menu's own
            // popup window closed, WSLg hid and showed the dialog the menu had opened.
#pragma warning disable AVALONIA_X11_CSD
            .With(new X11PlatformOptions
            {
                EnableDrawnDecorations = true,
                OverlayPopups = Environment.GetEnvironmentVariable("WSL_DISTRO_NAME") is not null,
            })
#pragma warning restore AVALONIA_X11_CSD
            .LogToTrace();
    }
}
