using CommunityToolkit.Mvvm.ComponentModel;
using RemlexonStudio.Core.ImportExport;
using StackExchange.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>One key found in the chosen files; its name can be changed before importing.</summary>
public sealed partial class ImportKeyRow(ImportedKey model, string file) : ObservableObject
{
    [ObservableProperty] private string _key = model.Name;
    [ObservableProperty] private string _status = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsError), nameof(IsMuted), nameof(IsDone))]
    private ImportRowKind _kind;

    public ImportedKey Model { get; } = model;

    public int Rows => Model.Rows.Count;

    public string File { get; } = file;

    public RedisType Existing { get; set; }

    public string Duplicate { get; set; }

    public bool IsError => Kind == ImportRowKind.Error;

    public bool IsMuted => Kind == ImportRowKind.Muted;

    public bool IsDone => Kind == ImportRowKind.Done;

    /// <summary>Raised when the user renames the key in the list.</summary>
    public event Action<ImportKeyRow> Renamed;

    partial void OnKeyChanged(string value)
    {
        Renamed?.Invoke(this);
    }
}
