namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>A dialog that produces a value, returned by <see cref="Services.IDialogService.ShowAsync{TResult}"/> after OK.</summary>
public abstract class DialogViewModel<TResult> : DialogViewModel
{
    public TResult Result { get; protected set; }
}
