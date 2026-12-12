using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RemlexonStudio.App.Services;
using RemlexonStudio.App.Utils;
using RemlexonStudio.App.ViewModels;
using RemlexonStudio.App.ViewModels.Dialogs;
using RemlexonStudio.App.Views;
using RemlexonStudio.App.Views.Dialogs;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        AppTheme.TrackIconPalettes(this);
        ButtonContentCentering.Attach();
        TreeItemSpacing.Attach();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        RegisterDialogs();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The splash shows while the settings and connections load, then hands
            // over to the main window.
            var splash = new SplashWindow();
            desktop.MainWindow = splash;
            splash.Opened += async (_, _) => await StartMainWindowAsync(desktop, splash);

            // Close multiplexers and SSH tunnels. Settings and connections are saved by the main
            // window as it closes (MainWindowViewModel.SaveOnExit).
            desktop.Exit += (_, _) =>
            {
                foreach (var connection in RedisCommunicator.Instance.GetConnections())
                {
                    connection.Disconnect();
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartMainWindowAsync(IClassicDesktopStyleApplicationLifetime desktop, SplashWindow splash)
    {
        // Let the splash paint before the (synchronous) settings load.
        await Task.Delay(200);

        MainWindowViewModel viewModel;
        var window = new MainWindow();

        try
        {
            viewModel = new MainWindowViewModel(RedisCommunicator.Instance, new DialogService(window));
        }
        catch (Exception ex)
        {
            // Report it and end, rather than leave the splash up with nothing behind it.
            await new DialogService(splash).MessageAsync($"Remlexon Studio could not start.{Environment.NewLine}{Environment.NewLine}{ex}", MessageBoxKind.Error);
            desktop.Shutdown(1);
            return;
        }

        window.DataContext = viewModel;
        desktop.MainWindow = window;
        window.RestoreSavedBounds();
        window.Show();
        splash.Close();

        await viewModel.ShowLoadWarningsAsync();
        await viewModel.CheckForUpdatesOnStartupAsync();
    }

    /// <summary>Which window shows which dialog view model. Every new dialog gets a line here.</summary>
    private static void RegisterDialogs()
    {
        DialogService.Register<MessageBoxViewModel, MessageBoxWindow>();
        DialogService.Register<ColorDialogViewModel, ColorDialog>();
        DialogService.Register<ConnectionDialogViewModel, ConnectionDialog>();
        DialogService.Register<AboutDialogViewModel, AboutDialog>();
        DialogService.Register<CustomizeToolbarsDialogViewModel, CustomizeToolbarsDialog>();
        DialogService.Register<LicenseDialogViewModel, LicenseDialog>();
        DialogService.Register<RenameKeyDialogViewModel, RenameKeyDialog>();
        DialogService.Register<BackupDialogViewModel, BackupDialog>();
        DialogService.Register<ConfigPropertyDialogViewModel, ConfigPropertyDialog>();
        DialogService.Register<SetTtlDialogViewModel, SetTtlDialog>();
        DialogService.Register<DeleteKeysDialogViewModel, DeleteKeysDialog>();
        DialogService.Register<FilterDialogViewModel, FilterDialog>();
        DialogService.Register<AddRowDialogViewModel, AddRowDialog>();
        DialogService.Register<StreamTrimDialogViewModel, StreamTrimDialog>();
        DialogService.Register<StreamGroupEditDialogViewModel, StreamGroupEditDialog>();
        DialogService.Register<AddKeyDialogViewModel, AddKeyDialog>();
        DialogService.Register<StreamGroupsDialogViewModel, StreamGroupsDialog>();
        DialogService.Register<CopyDatabaseDialogViewModel, CopyDatabaseDialog>();
        DialogService.Register<KeysExportWizardViewModel, KeysExportWizard>();
        DialogService.Register<KeysImportWizardViewModel, KeysImportWizard>();
        DialogService.Register<ImportExportSettingsDialogViewModel, ImportExportSettingsDialog>();
        DialogService.Register<UpdaterDialogViewModel, UpdaterDialog>();
    }
}
