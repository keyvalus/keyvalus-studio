using KeyvalusStudio.Core.Enums;

namespace KeyvalusStudio.Core.Models;

public class FilterModel
{
    public bool IsCustomPattern { get; set; }

    public string Pattern { get; set; }

    public string KeyName { get; set; }

    public FilterOperator Operator { get; set; }
}
