namespace RemlexonStudio.Core.Configuration.Options;

public class ProductUpdateOptions : IOptions
{
    public bool CheckUpdateOnStartup { get; set; }

    public void Reset()
    {
        CheckUpdateOnStartup = true;
    }
}