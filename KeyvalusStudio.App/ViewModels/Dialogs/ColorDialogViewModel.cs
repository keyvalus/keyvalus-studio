using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// Choose Color: the color picker behind a category's Color cell in Options. Opaque colors only,
/// as a category color is saved as #RRGGBB.
/// </summary>
public sealed partial class ColorDialogViewModel : DialogViewModel<Color>
{
    [ObservableProperty] private Color _color;

    public ColorDialogViewModel(Color color)
    {
        _color = Color.FromRgb(color.R, color.G, color.B);
        Title = "Choose Color";
    }

    protected override Task<bool> OnConfirmAsync()
    {
        Result = Color.FromRgb(Color.R, Color.G, Color.B);
        return Task.FromResult(true);
    }
}
