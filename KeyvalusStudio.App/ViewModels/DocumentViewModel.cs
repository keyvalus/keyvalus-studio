namespace KeyvalusStudio.App.ViewModels;

/// <summary>A tab of the document area: the Start Window, an open key, or a connection's tool.</summary>
public abstract class DocumentViewModel : CategoryMarkedViewModel
{
    public abstract string Title { get; }

    public abstract string Icon { get; }

    public virtual string Tooltip => Title;

    /// <summary>Window > Float: the document is in a window of its own instead of a tab.</summary>
    public bool IsFloating
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>The tab was closed (by the user, Close All, or its connection closing): stop timers, scans, subscriptions.</summary>
    public virtual void OnClosed()
    {
    }
}
