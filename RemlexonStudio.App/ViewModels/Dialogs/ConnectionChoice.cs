using Avalonia.Media;
using RemlexonStudio.Core.Configuration;
using RemlexonStudio.Core.Enums;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>A connection in a combo box, with its category's shape and color.</summary>
public sealed record ConnectionChoice(string Id, string Name, Geometry Shape, IBrush Brush)
{
    public bool HasShape => Shape is not null;

    public static IReadOnlyList<ConnectionChoice> All()
    {
        return
        [
            .. RedisCommunicator.Instance.GetConnections().OrderBy(c => c.Index).Select(c =>
            {
                // A connection can still point at a category deleted in Options: shown uncategorized.
                var category = c.CategoryId == Guid.Empty
                    ? null
                    : Config.Settings?.Category?.Categories?.FirstOrDefault(k => k.Id == c.CategoryId);

                return new ConnectionChoice(c.Id, c.Name,
                    category is null ? null : Icons.CategoryShape((CategoryShape)category.Shape),
                    category is null
                        ? null
                        : new SolidColorBrush(Color.FromArgb(category.Color.A, category.Color.R, category.Color.G,
                            category.Color.B)));
            })
        ];
    }
}
