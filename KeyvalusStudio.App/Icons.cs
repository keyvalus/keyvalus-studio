using Avalonia.Media;
using KeyvalusStudio.Core.Enums;

namespace KeyvalusStudio.App;

/// <summary>Paths of the app's SVG icons (Assets/Icons, Avalonia resources).</summary>
public static class Icons
{
    // The assembly name (the exe is Keyvalus.exe) is read, not written out, so a rename doesn't break the paths.
    private static readonly string Root = $"avares://{typeof(Icons).Assembly.GetName().Name}/Assets/Icons/";

    public static readonly string ConnOpened = Get("ConnOpened");
    public static readonly string ConnClosed = Get("ConnClosed");
    public static readonly string Database = Get("DB-NC");
    public static readonly string FolderOpened = Get("FolderOpened");
    public static readonly string FolderClosed = Get("FolderClosed");
    public static readonly string Key = Get("KeyFormNew");
    public static readonly string StartWindow = Get("StartWindow");

    public static string Get(string name)
    {
        return $"{Root}{name}.svg";
    }

    /// <summary>The marker drawn before a connection that belongs to a category (Production, Test, ...).</summary>
    public static Geometry CategoryShape(CategoryShape shape)
    {
        return Geometry.Parse(shape switch
        {
            Core.Enums.CategoryShape.Ellipse => "M6,1 A5,5 0 1 1 5.99,1 Z",
            Core.Enums.CategoryShape.Rhombus => "M6,0 L12,6 L6,12 L0,6 Z",
            Core.Enums.CategoryShape.Triangle => "M6,1 L12,11 L0,11 Z",
            _ => "M1,1 H11 V11 H1 Z"
        });
    }
}
