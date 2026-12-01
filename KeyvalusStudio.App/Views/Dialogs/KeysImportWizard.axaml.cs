using System.ComponentModel;
using KeyvalusStudio.App.Controls;
using KeyvalusStudio.App.ViewModels.Dialogs;

namespace KeyvalusStudio.App.Views.Dialogs;

public partial class KeysImportWizard : DialogWindow
{
    public KeysImportWizard()
    {
        InitializeComponent();
    }

    /// <summary>The File column only when several files were chosen (a column cannot bind its visibility).</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is KeysImportWizardViewModel vm)
        {
            KeysGrid.Columns[3].IsVisible = vm.ShowFileColumn;

            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(KeysImportWizardViewModel.ShowFileColumn))
                {
                    KeysGrid.Columns[3].IsVisible = vm.ShowFileColumn;
                }
            };
        }
    }
}
