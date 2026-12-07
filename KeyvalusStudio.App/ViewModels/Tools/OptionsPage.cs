namespace KeyvalusStudio.App.ViewModels.Tools;

/// <summary>A page in the Options tree: "Environment ⏵ General" and so on.</summary>
public sealed record OptionsPage(string Group, string Name, string Key)
{
    // ⏵ comes from Windows' Segoe UI Symbol; the bundled Inter (the UI font elsewhere) has no ⏵, but has ›.
    private static readonly string Separator = OperatingSystem.IsWindows() ? "⏵" : "›";

    public string Path => $"{Group} {Separator} {Name}";
}
