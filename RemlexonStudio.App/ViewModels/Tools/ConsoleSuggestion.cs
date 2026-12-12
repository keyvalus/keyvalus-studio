using RemlexonStudio.Core.Models;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>A row of the console's suggestion list: a command, subcommand or key, with the command's summary beside it.</summary>
public sealed record ConsoleSuggestion(string Text, CompletionKind Kind, CommandDoc Doc = null)
{
    public string Detail => Doc?.Summary ?? "";

    public bool IsKey => Kind == CompletionKind.Key;
}
