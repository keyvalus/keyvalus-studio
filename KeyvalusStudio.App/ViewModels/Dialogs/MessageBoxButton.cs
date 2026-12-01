using KeyvalusStudio.App.Services;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>One button of a message box.</summary>
public sealed record MessageBoxButton(string Text, MessageBoxResult Result, bool IsDefault);
