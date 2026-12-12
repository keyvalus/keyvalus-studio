using System.Collections.ObjectModel;
using RemlexonStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.Models;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Dialogs;

/// <summary>
/// A stream's consumer groups: XINFO GROUPS, the selected group's consumers
/// (XINFO CONSUMERS) and pending entries (XPENDING), and the commands that manage them. Every
/// command reloads the lot and keeps the group selected.
/// </summary>
public sealed partial class StreamGroupsDialogViewModel : DialogViewModel
{
    /// <summary>How many pending entries are listed per group.</summary>
    private const int PendingLimit = 1000;

    private readonly IRedisService _redis;
    private readonly IDialogService _dialogs;
    private readonly string _connectionId;
    private readonly int _databaseId;
    private readonly string _keyName;
    private readonly bool _readOnly;

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _groupsHeader = "Consumer Groups";
    [ObservableProperty] private string _consumersHeader = "Consumers";
    [ObservableProperty] private string _pendingHeader = "Pending Entries";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetIdCommand), nameof(DeleteGroupCommand))]
    private StreamGroupRow _selectedGroup;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteConsumerCommand))]
    private StreamConsumerRow _selectedConsumer;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewGroupCommand), nameof(SetIdCommand), nameof(DeleteGroupCommand),
        nameof(DeleteConsumerCommand), nameof(AckCommand), nameof(ClaimCommand), nameof(RefreshCommand))]
    private bool _working;

    /// <summary>Set by the view: the pending entries selected in the grid (several can be).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AckCommand), nameof(ClaimCommand))]
    private IReadOnlyList<StreamPendingRow> _selectedPending = [];

    public ObservableCollection<StreamGroupRow> Groups { get; } = [];
    public ObservableCollection<StreamConsumerRow> Consumers { get; } = [];
    public ObservableCollection<StreamPendingRow> Pending { get; } = [];

    public string ReadOnlyHint => _readOnly ? "The connection is read-only" : null;


    public StreamGroupsDialogViewModel(IRedisService redis, IDialogService dialogs, string connectionId, int databaseId, string keyName, StreamInfoModel info)
    {
        _redis = redis;
        _dialogs = dialogs;
        _connectionId = connectionId;
        _databaseId = databaseId;
        _keyName = keyName;
        _readOnly = redis.IsReadOnly(connectionId);

        Title = $"Stream Groups - {keyName}";
        ShowOk = false;
        CancelText = "Close";

        ShowInfo(info, null);
    }

    public static string FormatIdle(TimeSpan idle)
    {
        return idle.TotalDays >= 1 ? $"{(int)idle.TotalDays}d {idle:hh\\:mm\\:ss}"
            : idle.TotalSeconds >= 1 ? idle.ToString(@"hh\:mm\:ss")
            : $"{idle.TotalMilliseconds:0} ms";
    }

    private void ShowInfo(StreamInfoModel info, string selectGroup)
    {
        Summary = $"{info.Length:N0} entries    first ID {info.FirstEntryId ?? "-"}    last ID {info.LastEntryId ?? "-"}" +
                  (info.LastGeneratedId != info.LastEntryId ? $"    last generated {info.LastGeneratedId ?? "-"}" : "");

        GroupsHeader = info.Groups.Count == 0
            ? "Consumer Groups  (none: entries are only read with XREAD)"
            : $"Consumer Groups ({info.Groups.Count})";

        Groups.Clear();

        foreach (var g in info.Groups)
        {
            Groups.Add(new StreamGroupRow(g.Name, g.Consumers, g.Pending, g.LastDeliveredId, g.Lag, g));
        }

        SelectedGroup = Groups.FirstOrDefault(g => g.Group == selectGroup) ?? Groups.FirstOrDefault();

        if (SelectedGroup is null)
        {
            ShowGroup(null);
        }
    }

    partial void OnSelectedGroupChanged(StreamGroupRow value)
    {
        ShowGroup(value?.Model);
    }

    private void ShowGroup(StreamGroupModel group)
    {
        ConsumersHeader = group is null ? "Consumers" : $"Consumers of \"{group.Name}\" ({group.ConsumerList.Count})";

        Consumers.Clear();

        foreach (var c in group?.ConsumerList ?? [])
        {
            Consumers.Add(new StreamConsumerRow(c.Name, c.Pending, FormatIdle(c.Idle)));
        }

        _ = LoadPendingAsync(group);
    }

    private async Task LoadPendingAsync(StreamGroupModel group)
    {
        Pending.Clear();
        SelectedPending = [];

        if (group is null || group.Pending == 0)
        {
            PendingHeader = group is null ? "Pending Entries" : $"Pending Entries of \"{group.Name}\" (none)";
            return;
        }

        try
        {
            var pending = await _redis.GetStreamPending(_connectionId, _databaseId, _keyName, group.Name, count: PendingLimit);

            // The group changed while this was loading.
            if (SelectedGroup?.Group != group.Name)
            {
                return;
            }

            PendingHeader = pending.Count < group.Pending
                ? $"Pending Entries of \"{group.Name}\" (oldest {pending.Count:N0} of {group.Pending:N0})"
                : $"Pending Entries of \"{group.Name}\" ({pending.Count:N0})";

            foreach (var p in pending)
            {
                Pending.Add(new StreamPendingRow(p.Id, p.Consumer, FormatIdle(p.Idle), p.Deliveries));
            }
        }
        catch (Exception ex)
        {
            PendingHeader = $"Pending Entries of \"{group.Name}\": {RedisCommunicator.ErrorText(ex)}";
        }
    }

    /// <summary>Runs a command, then reloads everything and keeps the group selected.</summary>
    private async Task RunAsync(Func<Task> command, string selectGroup)
    {
        Working = true;

        try
        {
            await command();
        }
        catch (Exception ex)
        {
            await _dialogs.MessageAsync(RedisCommunicator.ErrorText(ex), MessageBoxKind.Error);
        }

        try
        {
            ShowInfo(await _redis.GetStreamInfo(_connectionId, _databaseId, _keyName), selectGroup);
        }
        catch (Exception ex)
        {
            await _dialogs.MessageAsync($"Could not reload the groups:{Environment.NewLine}{RedisCommunicator.ErrorText(ex)}", MessageBoxKind.Error);
        }
        finally
        {
            Working = false;
        }
    }

    private async Task<bool> Ask(string question)
    {
        return await _dialogs.MessageAsync(question, MessageBoxKind.Question, MessageBoxButtons.YesNo) ==
               MessageBoxResult.Yes;
    }

    private bool CanRefresh()
    {
        return !Working;
    }

    private bool CanWrite()
    {
        return !_readOnly && !Working;
    }

    private bool CanWriteGroup()
    {
        return CanWrite() && SelectedGroup is not null;
    }

    private bool CanWriteConsumer()
    {
        return CanWrite() && SelectedConsumer is not null;
    }

    private bool CanWritePending()
    {
        return CanWrite() && SelectedPending.Count > 0;
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task Refresh()
    {
        return RunAsync(() => Task.CompletedTask, SelectedGroup?.Group);
    }

    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task NewGroup()
    {
        if (await _dialogs.ShowAsync(StreamGroupEditDialogViewModel.ForNewGroup(_keyName)) is not { Name: { Length: > 0 } name } result)
        {
            return;
        }

        await RunAsync(() => _redis.CreateStreamGroup(_connectionId, _databaseId, _keyName, name, result.Value), name);
    }

    [RelayCommand(CanExecute = nameof(CanWriteGroup))]
    private async Task SetId()
    {
        if (SelectedGroup is not { } group ||
            await _dialogs.ShowAsync(StreamGroupEditDialogViewModel.ForSetId(_keyName, group.Group, group.LastDeliveredId)) is not { Value: { Length: > 0 } id })
        {
            return;
        }

        await RunAsync(() => _redis.SetStreamGroupId(_connectionId, _databaseId, _keyName, group.Group, id), group.Group);
    }

    [RelayCommand(CanExecute = nameof(CanWriteGroup))]
    private async Task DeleteGroup()
    {
        if (SelectedGroup is not { } group)
        {
            return;
        }

        var details = group.Pending > 0
            ? $" Its {group.Consumers:N0} consumers and {group.Pending:N0} unacknowledged entries go with it."
            : group.Consumers > 0 ? $" Its {group.Consumers:N0} consumers go with it." : "";

        if (await Ask($"Delete the consumer group \"{group.Group}\"?{details}"))
        {
            await RunAsync(() => _redis.DeleteStreamGroup(_connectionId, _databaseId, _keyName, group.Group), null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWriteConsumer))]
    private async Task DeleteConsumer()
    {
        if (SelectedGroup is not { } group || SelectedConsumer is not { } consumer)
        {
            return;
        }

        var details = consumer.Pending > 0
            ? $" Its {consumer.Pending:N0} unacknowledged entries are dropped from the group's pending list and will not be delivered again."
            : "";

        if (await Ask($"Delete the consumer \"{consumer.Consumer}\" from \"{group.Group}\"?{details}"))
        {
            await RunAsync(() => _redis.DeleteStreamConsumer(_connectionId, _databaseId, _keyName, group.Group, consumer.Consumer), group.Group);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWritePending))]
    private async Task Ack()
    {
        if (SelectedGroup is not { } group || SelectedPending.Select(p => p.Id).ToList() is not { Count: > 0 } ids)
        {
            return;
        }

        if (await Ask($"Acknowledge {ids.Count:N0} {(ids.Count == 1 ? "entry" : "entries")} for \"{group.Group}\"? They leave the pending list as processed."))
        {
            await RunAsync(() => _redis.AckStreamEntries(_connectionId, _databaseId, _keyName, group.Group, ids), group.Group);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWritePending))]
    private async Task Claim()
    {
        if (SelectedGroup is not { } group || SelectedPending.Select(p => p.Id).ToList() is not { Count: > 0 } ids)
        {
            return;
        }

        var dialog = StreamGroupEditDialogViewModel.ForClaim(_keyName, group.Group, ids.Count, group.Model.ConsumerList.Select(c => c.Name));

        if (await _dialogs.ShowAsync(dialog) is not { Value: { Length: > 0 } consumer })
        {
            return;
        }

        await RunAsync(() => _redis.ClaimStreamEntries(_connectionId, _databaseId, _keyName, group.Group, consumer, TimeSpan.Zero, ids), group.Group);
    }
}
