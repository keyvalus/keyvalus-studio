using System.Collections.ObjectModel;
using System.Diagnostics;
using RemlexonStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.Enums;
using RemlexonStudio.Core.ImportExport;
using RemlexonStudio.Core.Redis;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// Import Keys into the database it was opened on: Source (one CSV file, or one
/// file per key; the type comes from the file or is guessed, and can be changed), Existing keys
/// (skip, replace, or merge into them), Errors handling, then the import with progress, and a
/// Finish page that keeps every key's result.
/// </summary>
public sealed partial class KeysImportWizardViewModel : WizardViewModel
{
    private readonly IRedisService _redis;
    private readonly IDialogService _dialogs;
    private readonly string _connectionId;
    private readonly int _databaseId;
    private readonly List<(string Path, string Text)> _files = [];

    private bool _suppressReparse;

    [ObservableProperty] private string _filesText = "";
    [ObservableProperty] private RedisType _type = RedisType.String;
    [ObservableProperty] private string _typeHint;
    [ObservableProperty] private ImportKeyMode _mode = ImportKeyMode.Skip;
    [ObservableProperty] private WizardErrorMode _errorMode = WizardErrorMode.Abort;
    [ObservableProperty] private string _summary = "Choose the files to import.";
    [ObservableProperty] private bool _showFileColumn;

    // Import / Finish
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private double _progressMaximum = 1;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _resultText = "";
    [ObservableProperty] private string _resultDetails = "";
    [ObservableProperty] private bool _failed;

    protected override string RunStepName => "Import";

    protected override bool FinishResult => ImportedCount > 0;

    protected override bool CanStart => KeyRows.Any(r => WillWrite(r, Mode, Type));

    public IReadOnlyList<RedisType> Types { get; } =
        [RedisType.String, RedisType.List, RedisType.Set, RedisType.SortedSet, RedisType.Hash, RedisType.Stream];

    public ObservableCollection<ImportKeyRow> KeyRows { get; } = [];

    /// <summary>How many keys were written, so the caller knows whether to refresh the explorer.</summary>
    public int ImportedCount { get; private set; }

    public override string Heading => "Welcome to the Import Keys wizard";

    public override string Subheading => "You can use this wizard to import keys exported to CSV";

    public override string Icon => "/Assets/Icons/ImportKeys.svg";

    public bool Skip
    {
        get => Mode == ImportKeyMode.Skip;
        set => Mode = value ? ImportKeyMode.Skip : Mode;
    }

    public bool Replace
    {
        get => Mode == ImportKeyMode.Replace;
        set => Mode = value ? ImportKeyMode.Replace : Mode;
    }

    public bool Merge
    {
        get => Mode == ImportKeyMode.Merge;
        set => Mode = value ? ImportKeyMode.Merge : Mode;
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

    public KeysImportWizardViewModel(IRedisService redis, IDialogService dialogs, string connectionId, int databaseId)
        : base("Import", "Source", "Existing keys", "Errors handling")
    {
        _redis = redis;
        _dialogs = dialogs;
        _connectionId = connectionId;
        _databaseId = databaseId;

        Title = "Import Keys Wizard";
        ConnectionName = redis.GetConnection(connectionId).Name;
        DatabaseName = $"db{databaseId}";
    }

    partial void OnModeChanged(ImportKeyMode value)
    {
        OnPropertyChanged(nameof(Skip));
        OnPropertyChanged(nameof(Replace));
        OnPropertyChanged(nameof(Merge));
        UpdateStatuses();
    }

    partial void OnErrorModeChanged(WizardErrorMode value)
    {
        OnPropertyChanged(nameof(IgnoreErrors));
        OnPropertyChanged(nameof(PromptOnError));
        OnPropertyChanged(nameof(AbortOnError));
    }

    async partial void OnTypeChanged(RedisType value)
    {
        if (!_suppressReparse)
        {
            await Reparse();
        }
    }

    #region Source

    /// <summary>Takes the files, the type they record (or a guess) and lists their keys.</summary>
    public async Task LoadFiles(IReadOnlyList<(string Path, string Text)> files)
    {
        // Files from the current export record their type; files of different types cannot be imported in one go.
        var recorded = files.Select(f => CsvImport.ReadMarker(f.Text)?.Type).Where(t => t is not null).Distinct().ToList();

        if (recorded.Count > 1)
        {
            await _dialogs.MessageAsync($"The chosen files hold keys of different types ({string.Join(", ", recorded)}). Import them one type at a time.", MessageBoxKind.Error);
            return;
        }

        _files.Clear();
        _files.AddRange(files);

        FilesText = _files.Count == 1 ? _files[0].Path : $"{_files.Count} files in {Path.GetDirectoryName(_files[0].Path)}";
        ShowFileColumn = _files.Count > 1;

        _suppressReparse = true;
        Type = CsvImport.GuessType(_files[0].Text, _files.Count > 1);
        _suppressReparse = false;

        TypeHint = recorded.Count == 1
            ? "The type recorded in the file"
            : "Guessed from the content: the file is from an older export that does not record the type";

        await Reparse();
    }

    [RelayCommand]
    private async Task ChooseFiles()
    {
        if (!CanChangeStep)
        {
            return;
        }

        var paths = await _dialogs.OpenFilesAsync("Choose one export file, or one file per key", true,
            ("CSV files", ["*.csv"]), ("All files", ["*.*"]));

        if (paths.Count == 0)
        {
            return;
        }

        var files = new List<(string, string)>();

        foreach (var path in paths)
        {
            try
            {
                files.Add((path, await File.ReadAllTextAsync(path)));
            }
            catch (Exception ex)
            {
                await _dialogs.MessageAsync($"Could not read \"{path}\":{Environment.NewLine}{ex.Message}", MessageBoxKind.Error);
                return;
            }
        }

        await LoadFiles(files);
    }

    /// <summary>Reads every file as the chosen type and checks which keys exist already.</summary>
    private async Task Reparse()
    {
        if (_files.Count == 0)
        {
            return;
        }

        var type = Type;
        var files = _files.ToList();

        var keys = await Task.Run(() => files
            .SelectMany(f => CsvImport.Parse(f.Text, type, CsvImport.KeyNameFromFile(f.Path), Path.GetFileName(f.Path))
                .Select(k => (Key: k, File: Path.GetFileName(f.Path))))
            .ToList());

        foreach (var row in KeyRows)
        {
            row.Renamed -= OnRowRenamed;
        }

        KeyRows.Clear();

        foreach (var (key, file) in keys)
        {
            var row = new ImportKeyRow(key, file);
            row.Renamed += OnRowRenamed;
            KeyRows.Add(row);
        }

        await CheckExisting();
    }

    /// <summary>A renamed key: back to its file name when emptied, then checked again.</summary>
    private async void OnRowRenamed(ImportKeyRow row)
    {
        if (string.IsNullOrEmpty(row.Key))
        {
            row.Key = row.Model.Name;
            return;
        }

        row.Model.Name = row.Key;
        row.Existing = RedisType.None;

        await CheckExisting();
    }

    private async Task CheckExisting()
    {
        // A key named twice (in one file or across files) is imported once, from its first row.
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in KeyRows)
        {
            row.Duplicate = row.Model.Error is null && !seen.Add(row.Key) ? "Duplicate name: only the first is imported" : null;
        }

        var valid = KeyRows.Where(r => r.Model.Error is null && r.Duplicate is null).ToList();

        try
        {
            var types = await _redis.GetKeyTypes(_connectionId, _databaseId, [.. valid.Select(r => r.Key)]);

            for (var i = 0; i < valid.Count; i++)
            {
                valid[i].Existing = types[i];
            }
        }
        catch (Exception ex)
        {
            await _dialogs.MessageAsync($"Could not check which keys exist:{Environment.NewLine}{RedisCommunicator.ErrorText(ex)}", MessageBoxKind.Error);
        }

        UpdateStatuses();
    }

    private static bool WillWrite(ImportKeyRow row, ImportKeyMode mode, RedisType type)
    {
        return row.Model.Error is null && row.Duplicate is null &&
               (row.Existing == RedisType.None || mode == ImportKeyMode.Replace ||
                (mode == ImportKeyMode.Merge && row.Existing == type));
    }

    private void UpdateStatuses()
    {
        var type = Type;
        var mode = Mode;

        foreach (var row in KeyRows)
        {
            (row.Status, row.Kind) = row switch
            {
                { Model.Error: { } error } => (error, ImportRowKind.Error),
                { Duplicate: { } duplicate } => (duplicate, ImportRowKind.Muted),
                { Existing: RedisType.None } => ("New key", ImportRowKind.Normal),
                _ when mode == ImportKeyMode.Skip => ($"Exists ({row.Existing}): skipped", ImportRowKind.Muted),
                _ when mode == ImportKeyMode.Replace => (row.Existing == type ? "Exists: will be replaced" : $"Exists as {row.Existing}: will be replaced", ImportRowKind.Normal),
                _ when row.Existing == type => (type == RedisType.String ? "Exists: will be overwritten" : "Exists: rows will be added", ImportRowKind.Normal),
                _ => ($"Exists as {row.Existing}: cannot add to it", ImportRowKind.Error)
            };
        }

        var toWrite = KeyRows.Where(r => WillWrite(r, mode, type)).ToList();
        var problems = KeyRows.Count(r => r.Kind == ImportRowKind.Error);

        Summary = KeyRows.Count == 0
            ? _files.Count == 0 ? "Choose the files to import." : "No keys found in the chosen files."
            : $"{Plural(KeyRows.Count, "key")} found, {toWrite.Count:N0} to import ({Plural(toWrite.Sum(r => r.Rows), "row")})" +
              (problems > 0 ? $", {problems:N0} with problems" : "");

        RefreshCanStart();
    }

    #endregion

    #region Import

    protected override async Task RunAsync()
    {
        var type = Type;
        var mode = Mode;
        var work = KeyRows.Where(r => WillWrite(r, mode, type)).ToList();

        ProgressMaximum = Math.Max(work.Count, 1);
        ProgressValue = 0;
        ProgressText = $"Imported 0 keys of {work.Count:N0}";

        var stopwatch = Stopwatch.StartNew();
        var source = _files.Count == 1 ? Path.GetFileName(_files[0].Path) : $"{_files.Count} files";
        int imported = 0, skipped = 0, failed = 0;
        long rowsWritten = 0;
        string stoppedBy = null;

        foreach (var row in work)
        {
            try
            {
                if (await _redis.ImportKey(_connectionId, _databaseId, row.Key, type, row.Model.Rows, mode))
                {
                    imported++;
                    rowsWritten += row.Rows;
                    row.Status = row.Existing == RedisType.None ? "Imported" : mode == ImportKeyMode.Replace ? "Replaced" : "Added to existing key";
                    row.Kind = ImportRowKind.Done;
                }
                else
                {
                    // Created by someone else since the list was checked.
                    skipped++;
                    row.Status = "Exists: skipped";
                    row.Kind = ImportRowKind.Muted;
                }
            }
            catch (ReadOnlyConnectionException ex)
            {
                stoppedBy = ex.Message;
                break;
            }
            catch (Exception ex)
            {
                failed++;
                row.Status = $"Failed: {RedisCommunicator.ErrorText(ex)}";
                row.Kind = ImportRowKind.Error;

                if (!await ContinueAfterError(row.Key, ex))
                {
                    stoppedBy = $"at \"{row.Key}\"";
                    break;
                }
            }

            ProgressValue++;
            ProgressText = $"Imported {ProgressValue:N0} keys of {work.Count:N0}";
        }

        ImportedCount = imported;

        var summary = $"{Plural(imported, "key")} imported ({Plural(rowsWritten, "row")})" +
                      (skipped > 0 ? $", {skipped:N0} skipped" : "") +
                      (failed > 0 ? $", {failed:N0} failed" : "");

        _redis.LogOperation(_connectionId, _databaseId, "IMPORT", $"{source} ({type}, {mode})",
            stoppedBy is not null ? $"Stopped {stoppedBy} ({summary})" : failed > 0 ? summary : $"OK, {summary}",
            stopwatch.Elapsed, failed: stoppedBy is not null || failed > 0);

        Failed = stoppedBy is not null || failed > 0;
        ResultText = stoppedBy is not null ? "Keys Import stopped"
            : failed > 0 ? $"Keys Import finished with {Plural(failed, "error")}"
            : "Keys Import finished successfully!";

        var details = new List<string> { $"Imported {Plural(imported, "key")} ({Plural(rowsWritten, "row")})." };

        if (skipped > 0) details.Add($"Skipped {Plural(skipped, "key")} that already existed.");
        if (failed > 0) details.Add($"Errors count: {failed:N0}");
        if (stoppedBy is not null) details.Add($"Stopped {stoppedBy}.");

        ResultDetails = string.Join(Environment.NewLine, details);
    }

    private async Task<bool> ContinueAfterError(string key, Exception ex)
    {
        return ErrorMode switch
        {
            WizardErrorMode.Ignore => true,
            WizardErrorMode.Abort => false,
            _ => await _dialogs.MessageAsync(
                $"Error importing \"{key}\":{Environment.NewLine}{RedisCommunicator.ErrorText(ex)}{Environment.NewLine}{Environment.NewLine}Do you want to continue?",
                MessageBoxKind.Question, MessageBoxButtons.YesNo) == MessageBoxResult.Yes
        };
    }

    #endregion

    private static string Plural(long count, string noun)
    {
        return count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";
    }
}
