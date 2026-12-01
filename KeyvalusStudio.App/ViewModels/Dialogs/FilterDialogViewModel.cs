using KeyvalusStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyvalusStudio.Core.Enums;
using KeyvalusStudio.Core.Models;
using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels.Dialogs;

/// <summary>
/// Filter Settings of a database: a key name with an operator (Contains, Equals, Starts
/// With, Ends With), or a custom glob pattern. OK finds the matching keys; Clear removes the filter.
/// </summary>
public sealed partial class FilterDialogViewModel : DialogViewModel<FilterResult>
{
    private readonly string _connectionId;
    private readonly int _databaseId;
    private readonly IDialogService _dialogs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNameMode))]
    private bool _useCustomPattern;

    [ObservableProperty] private string _keyName;
    [ObservableProperty] private FilterOperatorItem _selectedOperator;
    [ObservableProperty] private string _pattern;

    public FilterDialogViewModel(string connectionId, int databaseId, FilterModel current, IDialogService dialogs)
    {
        _connectionId = connectionId;
        _databaseId = databaseId;
        _dialogs = dialogs;

        Title = "Filter Settings";
        ConnectionName = RedisCommunicator.Instance.GetConnection(connectionId).Name;
        DatabaseName = $"db{databaseId}";

        _selectedOperator = Operators[0];
        CanClear = current is not null;

        if (current is not null)
        {
            if (current.IsCustomPattern)
            {
                _useCustomPattern = true;
                _pattern = current.Pattern;
            }
            else
            {
                _selectedOperator = Operators.FirstOrDefault(o => o.Operator == current.Operator) ?? Operators[0];
                _keyName = current.KeyName ?? current.Pattern?.Replace("*", "");
            }
        }
    }

    public IReadOnlyList<FilterOperatorItem> Operators { get; } =
    [
        new(FilterOperator.Contains, "Contains", Icons.Get("Contains")),
        new(FilterOperator.Equals, "Equals", Icons.Get("Equals")),
        new(FilterOperator.StartWith, "Starts With", Icons.Get("BeginsWith")),
        new(FilterOperator.EndsWith, "Ends With", Icons.Get("EndsWith"))
    ];

    public bool IsNameMode => !UseCustomPattern;

    /// <summary>Clear is offered only when the database is filtered.</summary>
    public bool CanClear { get; }

    partial void OnUseCustomPatternChanged(bool value)
    {
        if (value)
        {
            KeyName = null;
            SelectedOperator = Operators[0];
        }
        else
        {
            Pattern = null;
        }
    }

    protected override async Task<bool> OnConfirmAsync()
    {
        FilterModel filter;

        if (UseCustomPattern)
        {
            if (string.IsNullOrEmpty(Pattern))
            {
                Error = "Enter a pattern.";
                return false;
            }

            filter = new FilterModel { IsCustomPattern = true, Pattern = Pattern };
        }
        else
        {
            if (string.IsNullOrEmpty(KeyName))
            {
                Error = "Enter a key name.";
                return false;
            }

            // The name is literal text, so glob characters in it are escaped; a custom pattern is used as typed.
            var literal = RedisPattern.Escape(KeyName);

            filter = new FilterModel
            {
                Operator = SelectedOperator.Operator,
                KeyName = KeyName,
                Pattern = SelectedOperator.Operator switch
                {
                    FilterOperator.Contains => $"*{literal}*",
                    FilterOperator.Equals => literal,
                    FilterOperator.StartWith => $"{literal}*",
                    _ => $"*{literal}"
                }
            };
        }

        var keys = await RedisCommunicator.Instance.FindKeys(_connectionId, _databaseId, filter.Pattern, Cancellation);

        if (keys.Count == 0 &&
            await _dialogs.MessageAsync("Key(s) not found! Still add this filter?", MessageBoxKind.Question, MessageBoxButtons.YesNo) != MessageBoxResult.Yes)
        {
            return false;
        }

        Result = new FilterResult(filter, keys);
        return true;
    }

    [RelayCommand]
    private void Clear()
    {
        Result = new FilterResult(null, []);
        Close(true);
    }
}
