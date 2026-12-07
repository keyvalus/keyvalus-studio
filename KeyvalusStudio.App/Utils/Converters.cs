using System.Globalization;
using Avalonia.Data.Converters;

namespace KeyvalusStudio.App.Utils;

public static class Converters
{
    /// <summary>A value as a one-item list: a locked ComboBox that shows a single, fixed choice
    /// (the wizards' Connection and Database).</summary>
    public static readonly IValueConverter One =
        new FuncValueConverter<object, object[]>(value => value is null ? [] : [value]);

    /// <summary>A count above one: the bottom panel shows its tabs only when it holds several panels.</summary>
    public static readonly IValueConverter MoreThanOne = new FuncValueConverter<int, bool>(count => count > 1);

    /// <summary>
    /// Memory Analyzer's Stop after, as spnMaxKeys' "#,##0 keys;;all keys": 0 shows "all keys",
    /// others "10,000 keys"; typing reads the digits back ("all", empty or none = 0).
    /// </summary>
    public static readonly IValueConverter KeyLimitText = new KeyLimitTextConverter();

    /// <summary>NumericUpDown's TextConverter: Convert reads typed text, ConvertBack shows the value.</summary>
    private sealed class KeyLimitTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var digits = new string((value as string ?? "").Where(char.IsDigit).ToArray());
            return decimal.TryParse(digits, CultureInfo.InvariantCulture, out var count) ? count : 0m;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is decimal count and > 0 ? $"{count:#,##0} keys" : "all keys";
        }
    }
}
