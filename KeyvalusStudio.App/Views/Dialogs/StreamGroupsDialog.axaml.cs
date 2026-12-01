using Avalonia.Controls;
using KeyvalusStudio.App.Controls;
using KeyvalusStudio.App.ViewModels.Dialogs;

namespace KeyvalusStudio.App.Views.Dialogs;

public partial class StreamGroupsDialog : DialogWindow
{
    public StreamGroupsDialog()
    {
        InitializeComponent();
    }

    /// <summary>Several pending entries can be selected; a binding cannot carry DataGrid.SelectedItems.</summary>
    private void OnPendingSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is StreamGroupsDialogViewModel vm)
        {
            vm.SelectedPending = PendingGrid.SelectedItems.OfType<StreamPendingRow>().ToList();
        }
    }
}
