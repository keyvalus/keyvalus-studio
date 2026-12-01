using Avalonia;
using Avalonia.Controls.Primitives;

namespace KeyvalusStudio.App.Controls;

/// <summary>
/// A bold caption followed by a line to the right edge: the "Connection Properties  ──────" labels
/// that group fields in the dialogs. Template in Themes/Controls.axaml.
/// </summary>
public class SectionHeader : TemplatedControl
{
    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<SectionHeader, string>(nameof(Text));

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}
