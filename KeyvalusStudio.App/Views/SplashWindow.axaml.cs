using Avalonia.Controls;

namespace KeyvalusStudio.App.Views;

/// <summary>Shown while the settings and connections load; see <see cref="App"/>.</summary>
public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();

        VersionText.Text = $"Version {typeof(Core.Redis.RedisCommunicator).Assembly.GetName().Version?.ToString(3)}";
    }
}
