using Avalonia;
using Avalonia.Controls;

namespace KeyvalusStudio.App.Controls;

/// <summary>
/// The frame of a dialog: "Connection: / Database:" at the
/// top with a line under it, the dialog's own fields, then an error line, a line and the OK / Cancel
/// buttons at the bottom right.
/// </summary>
/// <remarks>
/// Its template (Themes/Controls.axaml) binds to a <see cref="ViewModels.Dialogs.DialogViewModel"/>
/// DataContext, so a dialog only supplies its fields as Content:
/// <code>
/// &lt;c:DialogWindow ...&gt;
///     &lt;controls:DialogLayout&gt; ...fields... &lt;/controls:DialogLayout&gt;
/// &lt;/c:DialogWindow&gt;
/// </code>
/// </remarks>
public class DialogLayout : ContentControl
{
    /// <summary>Extra footer content on the left, such as "Test Connection" or a wizard's Back / Next.</summary>
    public static readonly StyledProperty<object> FooterContentProperty =
        AvaloniaProperty.Register<DialogLayout, object>(nameof(FooterContent));

    public object FooterContent
    {
        get => GetValue(FooterContentProperty);
        set => SetValue(FooterContentProperty, value);
    }
}
