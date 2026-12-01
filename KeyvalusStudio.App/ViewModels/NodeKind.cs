namespace KeyvalusStudio.App.ViewModels;

public enum NodeKind
{
    Server,
    Database,
    Folder,
    Key,

    /// <summary>"Loading…" under a node that was not opened yet, or "… N more" under a long list.</summary>
    Message
}
