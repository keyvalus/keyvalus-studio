using Avalonia.Controls;

namespace KeyvalusStudio.App.Controls;

/// <summary>
/// The frame of a wizard (Export / Import Keys): the steps on the left, the heading at the
/// top, the step's page as Content, and Back / Next / Execute / Cancel at the bottom. The template
/// (Themes/Controls.axaml) binds to a <see cref="ViewModels.Dialogs.WizardViewModel"/>.
/// </summary>
public class WizardLayout : ContentControl
{
}
