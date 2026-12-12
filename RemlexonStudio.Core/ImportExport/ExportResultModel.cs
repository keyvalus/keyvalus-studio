namespace RemlexonStudio.Core.ImportExport;

public class ExportResultModel(string exportResult, int errorsCount, int exportedRowsCount)
{
    public string ExportResult { get; set; } = exportResult;

    public int ErrorsCount { get; set; } = errorsCount;

    public int ExportedRowsCount { get; set; } = exportedRowsCount;
}