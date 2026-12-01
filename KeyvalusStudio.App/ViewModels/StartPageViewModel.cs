using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels;

public sealed class StartPageViewModel(MainWindowViewModel shell) : DocumentViewModel
{
    public MainWindowViewModel Shell { get; } = shell;

    /// <summary>"Version: 1.0", from the Core library's version.</summary>
    public string Version { get; } = $"Version: {typeof(RedisCommunicator).Assembly.GetName().Version?.ToString(2)}";

    public override string Title => "Start Window";

    public override string Icon => Icons.StartWindow;
}
