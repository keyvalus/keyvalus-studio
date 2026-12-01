using KeyvalusStudio.Core.Models;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>What the Filter dialog decided: a filter and the keys it matches, or <see cref="Filter"/> null for Clear.</summary>
public sealed record FilterResult(FilterModel Filter, IReadOnlyList<string> Keys);
