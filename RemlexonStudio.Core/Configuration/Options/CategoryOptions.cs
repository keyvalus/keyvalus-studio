using RemlexonStudio.Core.Enums;

namespace RemlexonStudio.Core.Configuration.Options;

public class CategoryOptions : IOptions
{
    public List<CategoryModel> Categories { get; set; } = [];

    public void Reset()
    {
        Categories =
        [
            new CategoryModel
            {
                Id = Guid.NewGuid(),
                Name = "Production",
                Shape = (int)CategoryShape.Rectangle,
                Color = Color.FromArgb(191, 0, 0)
            },

            new CategoryModel
            {
                Id = Guid.NewGuid(),
                Name = "Development",
                Shape = (int)CategoryShape.Rectangle,
                Color = Color.FromArgb(6, 105, 197)
            },

            new CategoryModel
            {
                Id = Guid.NewGuid(),
                Name = "Test",
                Shape = (int)CategoryShape.Rectangle,
                Color = Color.FromArgb(56, 138, 52)
            }
        ];
    }
}