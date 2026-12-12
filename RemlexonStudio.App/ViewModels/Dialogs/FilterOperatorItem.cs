using RemlexonStudio.Core.Enums;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>One entry of the Operator list, with its icon.</summary>
public sealed record FilterOperatorItem(FilterOperator Operator, string Text, string Icon);
