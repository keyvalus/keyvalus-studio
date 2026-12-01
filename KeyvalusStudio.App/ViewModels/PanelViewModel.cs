namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// A tab of the bottom panel: Output, and each connection's Console, docked as a tab next to Output.
/// </summary>
public abstract class PanelViewModel : CategoryMarkedViewModel
{
    public abstract string Title { get; }

    public abstract string Icon { get; }

    /// <summary>The panel was closed: release what it holds.</summary>
    public virtual void OnClosed()
    {
    }
}
