namespace KeyvalusStudio.Core.Enums;

public enum NewVersionStatus
{
    Available,
    AlreadyInstalled,
    CantReachService,

    /// <summary>The app runs from a build folder, not from an installation, so it cannot update itself.</summary>
    NotInstalled
}
