namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A page in the Options tree: "Environment ⏵ General" and so on.</summary>
public sealed record OptionsPage(string Group, string Name, string Key)
{
    public string Path => $"{Group} ⏵ {Name}";
}
