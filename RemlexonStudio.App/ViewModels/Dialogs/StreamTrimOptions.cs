namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>The XTRIM options chosen in <see cref="StreamTrimDialogViewModel"/>.</summary>
public sealed record StreamTrimOptions(long? MaxLength, string MinId, bool Approximate);
