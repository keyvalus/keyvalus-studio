namespace RemlexonStudio.Core.Models.Rows;

/// <summary>
/// One row of a collection value. <see cref="Column1"/> is the hash field, sorted-set score or
/// stream ID (null for lists and sets); <see cref="Column2"/> the value as stored (a stream entry's
/// fields on one line); <see cref="Detail"/> what the value pane shows when it differs (a stream
/// entry's fields as JSON).
/// </summary>
public sealed record ValueRow(int N, string Column1, string Column2, string Detail = null)
{
    private const int MaxCellLength = 500;

    /// <summary>List elements: the position in the list when loaded (LSET / LREM check against it).</summary>
    public long Index { get; init; }

    /// <summary>Sorted-set members: the exact score, kept so an untouched score is saved unchanged.</summary>
    public double Score { get; init; }

    /// <summary>
    /// The value as stored, for the Hex, Binary and decoding views (binary data doesn't survive the text in
    /// <see cref="Column2"/>). Null for stream entries, whose detail is built from their fields.
    /// </summary>
    public byte[] Bytes { get; init; }

    /// <summary>The value on one line, cut short: the value pane below the grid shows all of it.</summary>
    public string Column2Display => OneLine(Column2);

    public string DetailValue => Detail ?? Column2;

    private static string OneLine(string value)
    {
        var text = value.Replace("\r", "").Replace('\n', ' ');

        return text.Length <= MaxCellLength ? text : $"{text[..MaxCellLength]}…";
    }
}
