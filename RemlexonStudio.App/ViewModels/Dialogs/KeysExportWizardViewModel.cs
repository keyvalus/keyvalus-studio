using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using RemlexonStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.ImportExport;
using RemlexonStudio.Core.Redis;
using RemlexonStudio.Core;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Export Keys: Source (the keys of one type, by pattern; Find lists them), Output
/// settings (one CSV file, or one file per key, with an optional timestamp), Errors handling, then
/// the export with progress and a Finish page. One line in Output sums it up.
/// </summary>
public sealed partial class KeysExportWizardViewModel : WizardViewModel
{
    private const string FileExtension = ".csv";

    private readonly IDialogService _dialogs;

    [ObservableProperty] private RedisType _type = RedisType.String;
    [ObservableProperty] private string _keyPattern;
    [ObservableProperty] private bool _isTypeLocked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SingleFile))]
    private bool _separateFiles = true;

    [ObservableProperty] private bool _canSeparateFiles;
    [ObservableProperty] private string _fileName;
    [ObservableProperty] private string _folder;
    [ObservableProperty] private bool _addTimestamp;
    [ObservableProperty] private WizardErrorMode _errorMode = WizardErrorMode.Abort;

    // Progress (the Export step)
    [ObservableProperty] private string _fileText = "";
    [ObservableProperty] private double _fileMaximum = 1;
    [ObservableProperty] private double _fileProgress;
    [ObservableProperty] private string _filesText = "";
    [ObservableProperty] private double _filesMaximum = 1;
    [ObservableProperty] private double _filesProgress;

    // Finish
    [ObservableProperty] private string _resultText = "";
    [ObservableProperty] private string _errorsText = "";
    [ObservableProperty] private string _rowsText = "";
    [ObservableProperty] private bool _failed;

    protected override string RunStepName => "Export";

    public KeysTarget Target { get; }

    public IReadOnlyList<RedisType> Types { get; } =
        [RedisType.String, RedisType.Set, RedisType.SortedSet, RedisType.List, RedisType.Hash, RedisType.Stream];

    public bool IsPatternReadOnly { get; }

    public bool SingleFile
    {
        get => !SeparateFiles;
        set => SeparateFiles = !value;
    }

    public bool IgnoreErrors
    {
        get => ErrorMode == WizardErrorMode.Ignore;
        set => ErrorMode = value ? WizardErrorMode.Ignore : ErrorMode;
    }

    public bool PromptOnError
    {
        get => ErrorMode == WizardErrorMode.Prompt;
        set => ErrorMode = value ? WizardErrorMode.Prompt : ErrorMode;
    }

    public bool AbortOnError
    {
        get => ErrorMode == WizardErrorMode.Abort;
        set => ErrorMode = value ? WizardErrorMode.Abort : ErrorMode;
    }

    /// <summary>The keys Find listed on the Source page.</summary>
    public ObservableCollection<string> FoundKeys { get; } = [];

    public override string Heading => "Welcome to the Export Keys wizard";

    public override string Subheading => "You can use this wizard to export keys";

    public override string Icon => "/Assets/Icons/ExportKeys.svg";

    public KeysExportWizardViewModel(KeysTarget target, IDialogService dialogs)
        : base("Export", "Source", "Output settings", "Errors handling")
    {
        Target = target;
        _dialogs = dialogs;

        Title = "Export Keys Wizard";

        var connection = RedisCommunicator.Instance.GetConnection(target.ConnectionId);
        ConnectionName = connection.Name;
        DatabaseName = $"db{target.DatabaseId}";

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        _fileName = Path.Combine(desktop, $"Keys{FileExtension}");
        _folder = desktop;

        _keyPattern = target.Kind switch
        {
            NodeKind.Folder => RedisPattern.ForFolder(target.FolderPath ?? "", connection.NamespaceSeparator),
            NodeKind.Key => RedisPattern.Escape(target.KeyName ?? ""),
            _ => target.FilterPattern ?? connection.FilterPattern ?? "*"
        };

        IsPatternReadOnly = target.Kind is NodeKind.Folder or NodeKind.Key;
        UpdateSeparateFiles();

        _ = Prepare();
    }

    protected override string Validate()
    {
        return SeparateFiles ? string.IsNullOrWhiteSpace(Folder) ? "Choose a folder to export to." : null
            : string.IsNullOrWhiteSpace(FileName) ? "Choose a file to export to." : null;
    }

    /// <summary>Runs the export and always ends on the Finish page.</summary>
    protected override async Task RunAsync()
    {
        var destination = SeparateFiles ? Folder : FileName;
        var stopwatch = Stopwatch.StartNew();
        ExportResultModel result;
        var failed = false;

        try
        {
            var keys = Target.Kind == NodeKind.Key && Target.KeyName is { } single
                ? [single]
                : await RedisCommunicator.Instance.FindKeys(Target.ConnectionId, Target.DatabaseId, KeyPattern, Type);

            (result, failed) = SeparateFiles ? await ExportSeparateFiles(keys) : await ExportSingleFile(keys);

            var summary = $"{keys.Count:N0} keys, {result.ExportedRowsCount:N0} rows";

            Log(destination, stopwatch, failed ? $"stopped after an error ({summary}, {result.ErrorsCount:N0} errors)"
                : result.ErrorsCount == 0 ? $"OK, {summary}" : $"OK, {summary}, {result.ErrorsCount:N0} keys failed", failed);
        }
        catch (Exception ex)
        {
            result = new ExportResultModel($"Keys Export failed: {ex.Message}", 1, 0);
            failed = true;
            Log(destination, stopwatch, RedisCommunicator.ErrorText(ex), true);
        }

        Failed = failed || result.ErrorsCount != 0;
        ResultText = result.ExportResult;
        ErrorsText = $"Errors count: {result.ErrorsCount}";
        RowsText = $"Exported {result.ExportedRowsCount} rows.";
    }

    partial void OnTypeChanged(RedisType value)
    {
        UpdateSeparateFiles();
    }

    /// <summary>The export's one line in the Output window.</summary>
    private void Log(string destination, Stopwatch stopwatch, string text, bool isFailure)
    {
        RedisCommunicator.Instance.LogOperation(Target.ConnectionId, Target.DatabaseId,
            "EXPORT", $"{KeyPattern} → {destination}", text, stopwatch.Elapsed, isFailure);
    }

    /// <summary>A string is one row: all strings go into one file.</summary>
    private void UpdateSeparateFiles()
    {
        CanSeparateFiles = Type != RedisType.String;

        if (!CanSeparateFiles)
        {
            SeparateFiles = false;
        }
    }

    /// <summary>A key's own type, fixed; a folder's keys listed straight away.</summary>
    private async Task Prepare()
    {
        try
        {
            switch (Target.Kind)
            {
                case NodeKind.Key when Target.KeyName is { } key:
                    Type = await RedisCommunicator.Instance.GetKeyType(Target.ConnectionId, Target.DatabaseId, key);
                    IsTypeLocked = true;
                    FoundKeys.Add(key);
                    break;
                case NodeKind.Folder:
                    await Find();
                    break;
            }
        }
        catch (Exception ex)
        {
            Error = RedisCommunicator.ErrorText(ex);
        }
    }

    /// <summary>Find: the keys of the chosen type that match the pattern.</summary>
    [RelayCommand]
    private async Task Find()
    {
        Error = null;
        FoundKeys.Clear();

        try
        {
            var keys = Target.Kind == NodeKind.Key && Target.KeyName is { } key
                ? [key]
                : await RedisCommunicator.Instance.FindKeys(Target.ConnectionId, Target.DatabaseId, KeyPattern, Type);

            foreach (var k in keys)
            {
                FoundKeys.Add(k);
            }
        }
        catch (Exception ex)
        {
            Error = RedisCommunicator.ErrorText(ex);
        }
    }

    [RelayCommand]
    private async Task BrowseFile()
    {
        var path = await _dialogs.SaveFileAsync("Export Keys", "Keys.csv", "csv", ("CSV Files", ["*.csv"]));

        if (path is not null)
        {
            FileName = Path.ChangeExtension(path, "csv");
        }
    }

    [RelayCommand]
    private async Task BrowseFolder()
    {
        if (await _dialogs.PickFolderAsync("Export Keys to a folder") is { } folder)
        {
            Folder = folder;
        }
    }

    private static ExportResultModel BuildResult(int errorsCount, int exportedRowsCount, bool aborted)
    {
        return new ExportResultModel(aborted ? "Keys Export failed"
            : errorsCount == 0 ? "Keys Export finished successfully!"
            : $"Keys Export finished with {errorsCount} error(s)", errorsCount, exportedRowsCount);
    }

    /// <summary>Every failure is counted whatever the mode; returns true to carry on.</summary>
    private async Task<bool> ContinueAfterError(string key, Exception e)
    {
        return ErrorMode switch
        {
            WizardErrorMode.Ignore => true,
            WizardErrorMode.Abort => false,
            _ => await _dialogs.MessageAsync(
                $"Error exporting \"{key}\":{Environment.NewLine}{e.Message}{Environment.NewLine}{Environment.NewLine}Do you want to continue?",
                MessageBoxKind.Question, MessageBoxButtons.YesNo) == MessageBoxResult.Yes
        };
    }

    private async Task<(ExportResultModel, bool)> ExportSingleFile(IReadOnlyList<string> keys)
    {
        int errors = 0, rowsCount = 0;
        FileMaximum = Math.Max(keys.Count, 1);
        FileProgress = 0;

        var csv = new StringBuilder();
        csv.Append($"sep={Constants.CsvSeparator}\r\n");
        CsvExport.AppendMarker(csv, Type);

        var db = RedisCommunicator.Instance.GetDatabase(Target.ConnectionId, Target.DatabaseId);

        for (var index = 0; index < keys.Count; index++)
        {
            var key = keys[index];

            try
            {
                // Each key's rows apart, so a key that fails half way leaves nothing behind.
                var rows = new StringBuilder();

                if (Type != RedisType.String)
                {
                    CsvExport.AppendKeyHeader(rows, Type, key);
                }

                rowsCount += await AppendValues(db, Type, key, rows, includeKeyInStringRow: true);
                csv.Append(rows);
            }
            catch (Exception e)
            {
                errors++;

                if (!await ContinueAfterError(key, e))
                {
                    // Nothing is written for an aborted export.
                    return (BuildResult(errors, 0, aborted: true), true);
                }
            }

            FileText = $"Exported {index + 1} keys from {keys.Count}!";
            FileProgress = index + 1;
        }

        var path = AddTimestamp ? CsvExport.AddTimestamp(FileName, DateTime.Now, FileExtension) : FileName;

        // Overwrite: appending piled a second "sep=" line and duplicate rows onto an earlier export.
        await File.WriteAllTextAsync(path, csv.ToString());

        return (BuildResult(errors, rowsCount, aborted: false), false);
    }

    private async Task<(ExportResultModel, bool)> ExportSeparateFiles(IReadOnlyList<string> keys)
    {
        int errors = 0, rowsCount = 0;
        var aborted = false;

        FilesMaximum = Math.Max(keys.Count, 1);
        FilesProgress = 0;
        FilesText = $"Exported 0 files from {keys.Count}!";

        var db = RedisCommunicator.Instance.GetDatabase(Target.ConnectionId, Target.DatabaseId);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var suffix = AddTimestamp ? $"_{DateTime.Now:yyyyMMddHHmmssffff}" : "";

        for (var index = 0; index < keys.Count; index++)
        {
            var key = keys[index];

            try
            {
                var csv = new StringBuilder();
                csv.Append($"sep={Constants.CsvSeparator}\r\n");
                CsvExport.AppendMarker(csv, Type, key);

                var rows = await AppendValues(db, Type, key, csv, includeKeyInStringRow: false);
                var fileName = CsvExport.ToFileName(key, suffix, FileExtension, usedNames);

                await File.WriteAllTextAsync(Path.Combine(Folder, fileName), csv.ToString());

                rowsCount += rows;
                FileText = $"Exported {rows} rows of {key}";
                FileMaximum = Math.Max(rows, 1);
                FileProgress = Math.Max(rows, 1);
            }
            catch (Exception e)
            {
                errors++;

                if (!await ContinueAfterError(key, e))
                {
                    aborted = true;
                    break;
                }
            }

            FilesText = $"Exported {index + 1} files from {keys.Count}!";
            FilesProgress = index + 1;
        }

        return (BuildResult(errors, rowsCount, aborted), aborted);
    }

    /// <summary>One key's rows; scores in the invariant culture so "1,5" never lands in a comma-separated file.</summary>
    private static async Task<int> AppendValues(IDatabase db, RedisType type, string key, StringBuilder csv, bool includeKeyInStringRow)
    {
        var rows = 0;

        switch (type)
        {
            case RedisType.String:
                var value = (await db.StringGetAsync(key)).ToString() ?? "";

                if (includeKeyInStringRow)
                {
                    CsvExport.AppendRow(csv, key, value);
                }
                else
                {
                    CsvExport.AppendRow(csv, value);
                }

                rows++;
                break;
            case RedisType.List:
                foreach (var item in await db.ListRangeAsync(key)) { CsvExport.AppendRow(csv, item.ToString() ?? ""); rows++; }
                break;
            case RedisType.Set:
                foreach (var item in await db.SetMembersAsync(key)) { CsvExport.AppendRow(csv, item.ToString() ?? ""); rows++; }
                break;
            case RedisType.SortedSet:
                foreach (var item in await db.SortedSetRangeByRankWithScoresAsync(key))
                {
                    CsvExport.AppendRow(csv, item.Score.ToString("R", CultureInfo.InvariantCulture), item.Element.ToString() ?? "");
                    rows++;
                }
                break;
            case RedisType.Hash:
                foreach (var item in await db.HashGetAllAsync(key)) { CsvExport.AppendRow(csv, item.Name.ToString() ?? "", item.Value.ToString() ?? ""); rows++; }
                break;
            case RedisType.Stream:
                // One row per entry: its ID and its fields as a JSON object.
                foreach (var entry in await db.StreamRangeAsync(key))
                {
                    CsvExport.AppendRow(csv, entry.Id.ToString(), StreamFields.ToJson(entry.Values.Select(v => (v.Name.ToString(), v.Value.ToString()))));
                    rows++;
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }

        return rows;
    }

    partial void OnErrorModeChanged(WizardErrorMode value)
    {
        OnPropertyChanged(nameof(IgnoreErrors));
        OnPropertyChanged(nameof(PromptOnError));
        OnPropertyChanged(nameof(AbortOnError));
    }
}
