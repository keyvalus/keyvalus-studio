namespace RemlexonStudio.App.Utils;

/// <summary>
/// The SVG palette CSS for the current theme, as a bound source rather than a DynamicResource. Icons
/// in a menu that has not been opened yet miss resource-change notifications and kept the palette
/// they started with (light gray gears in the dark Tools menu); a binding to this object updates
/// them wherever they are.
/// </summary>
public sealed class IconPalettes : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

    public string Css
    {
        get;
        set => Set(ref field, value, nameof(Css));
    } = "";

    public string DisabledCss
    {
        get;
        set => Set(ref field, value, nameof(DisabledCss));
    } = "";

    public string SubtleCss
    {
        get;
        set => Set(ref field, value, nameof(SubtleCss));
    } = "";

    private void Set(ref string field, string value, string name)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
    }
}
