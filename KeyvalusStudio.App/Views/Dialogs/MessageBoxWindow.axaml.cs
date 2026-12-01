using KeyvalusStudio.App.Controls;

namespace KeyvalusStudio.App.Views.Dialogs;

/// <summary>Shown by <see cref="Services.IDialogService.MessageAsync"/>.</summary>
public partial class MessageBoxWindow : DialogWindow
{
    public MessageBoxWindow()
    {
        InitializeComponent();
    }
}
