using System.Diagnostics;
using KeyvalusStudio.App.Services;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Redis;
using StackExchange.Redis;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>Help > About: versions, the copyright notice and a License Terms button.</summary>
public sealed partial class AboutDialogViewModel : DialogViewModel
{
    private readonly IDialogService _dialogs;

    public AboutDialogViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;

        Title = "About Keyvalus Studio";
        ShowCancel = false;
    }

    /// <summary>The app's version, which is the shared Core library's.</summary>
    public string ProgramVersion { get; } = typeof(RedisCommunicator).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    public string DotNetVersion { get; } = Environment.Version.ToString();

    public string StackExchangeRedisVersion { get; } =
        Version.TryParse(FileVersionInfo.GetVersionInfo(typeof(ConnectionMultiplexer).Assembly.Location).FileVersion, out var v)
            ? $"{v.Major}.{v.Minor}.{v.Build}"
            : "unknown";

    public string AvaloniaVersion { get; } = typeof(Avalonia.Application).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    public string Copyright { get; } = $"© {DateTime.UtcNow.Year} Khvicha Gvalia. All rights reserved.";

    [RelayCommand]
    private Task LicenseTerms() => _dialogs.ShowAsync(new LicenseDialogViewModel(Copyright));
}
