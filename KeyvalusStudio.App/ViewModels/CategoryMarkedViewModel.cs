using Avalonia.Media;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// A tab that shows its connection's category marker after the icon: documents and the bottom
/// panel's consoles.
/// </summary>
public abstract class CategoryMarkedViewModel : ViewModelBase
{
    /// <summary>The connection whose category is shown; nothing when null or the connection has no category.</summary>
    public virtual string CategoryConnectionId => null;

    public Geometry CategoryShape => Category is { } c ? Icons.CategoryShape((Core.Enums.CategoryShape)c.Shape) : null;

    public IBrush CategoryBrush =>
        Category is { } c
            ? new SolidColorBrush(Color.FromArgb(c.Color.A, c.Color.R, c.Color.G, c.Color.B))
            : null;

    public bool HasCategory => Category is not null;

    private Core.Configuration.CategoryModel Category =>
        CategoryConnectionId is { } id && RedisCommunicator.Instance.GetConnection(id) is { } connection
            ? Core.Configuration.Config.Settings?.Category?.Categories?.FirstOrDefault(c => c.Id == connection.CategoryId)
            : null;

    /// <summary>Categories or a connection's category changed.</summary>
    public void RefreshCategory()
    {
        OnPropertyChanged(nameof(CategoryShape));
        OnPropertyChanged(nameof(CategoryBrush));
        OnPropertyChanged(nameof(HasCategory));
    }
}
