namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A group of pages in the Options tree.</summary>
public sealed record OptionsGroup(string Name, IReadOnlyList<OptionsPage> Pages);
