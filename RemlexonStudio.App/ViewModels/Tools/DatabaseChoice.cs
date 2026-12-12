namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>A database in the Database combo: "db0 (1,234 keys)".</summary>
public sealed record DatabaseChoice(int Id, int Keys = -1)
{
    public override string ToString()
    {
        return Keys > 0 ? $"db{Id} ({Keys:N0} keys)" : $"db{Id}";
    }
}
