namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>License Terms: the license agreement and the third-party notices.</summary>
public sealed class LicenseDialogViewModel : DialogViewModel
{
    public string Copyright { get; }

    public LicenseDialogViewModel(string copyright)
    {
        Title = "License Terms";
        ShowCancel = false;
        Copyright = copyright;
    }
}
