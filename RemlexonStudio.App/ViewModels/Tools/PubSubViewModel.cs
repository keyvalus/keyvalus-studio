using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using RemlexonStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RemlexonStudio.Core.Models;
using RemlexonStudio.Core.Redis;

namespace RemlexonStudio.App.ViewModels.Tools;

/// <summary>
/// Pub/Sub, one tab per connection: SUBSCRIBE / PSUBSCRIBE (a glob in the name ticks
/// Pattern), the channels that have subscribers on the server (double-click to subscribe), the
/// messages as they come (Pause / Clear, newest followed), the selected message (JSON indented),
/// and PUBLISH. Closing the tab, or the connection, unsubscribes everything.
/// </summary>
public sealed partial class PubSubViewModel : ToolDocumentViewModel
{
    // The list may run this far past MaxMessages before the oldest are dropped, so trimming is one
    // step every few hundred messages rather than one per message.
    private const int TrimSlack = 500;

    // Channels / patterns whose SUBSCRIBE is on its way: a second Enter or double-click while the
    // first is in flight would otherwise pass the duplicate check and subscribe twice.
    private readonly HashSet<(string Name, bool IsPattern)> _subscribing = [];

    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly bool _readOnly;

    // Messages arrive on a background thread and wait here; the timer moves them into the list on
    // the UI thread a few times a second, so a busy channel costs one list update per tick.
    private readonly ConcurrentQueue<PubSubMessage> _incoming = new();
    private readonly DispatcherTimer _flushTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _rateWatch = Stopwatch.StartNew();
    private int _incomingCount;
    private long _totalReceived;
    private long _rateTotal;
    private double _rate;
    private bool _closed;
    private bool _loadingChannels;

    [ObservableProperty] private string _channel = "";
    [ObservableProperty] private bool _isPattern;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnsubscribeCommand))]
    private SubscriptionRow _selectedSubscription;

    [ObservableProperty] private PubSubChannelModel _selectedChannel;
    [ObservableProperty] private PubSubMessage _selectedMessage;
    [ObservableProperty] private string _selectedMessageText = "";
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _stats = "";
    [ObservableProperty] private string _channelsInfo = "";

    [ObservableProperty] private string _publishChannel = "";
    [ObservableProperty] private string _publishMessage = "";
    [ObservableProperty] private string _publishResult = "";

    /// <summary>The newest messages kept in the list; older ones are dropped as new ones arrive.</summary>
    public const int MaxMessages = 10_000;

    public override string Title => $"Pub/Sub - {ConnectionName}";

    public override string Icon => Icons.Get("PubSub");

    public ObservableCollection<SubscriptionRow> Subscriptions { get; } = [];
    public ObservableCollection<PubSubChannelModel> Channels { get; } = [];
    public MessageList Messages { get; } = [];

    public bool CanPublish => !_readOnly;

    /// <summary>Raised after new messages were added while following the newest one, so the view scrolls.</summary>
    public event Action MessagesAdded;

    private IDialogService Dialogs => Shell.Dialogs;

    public PubSubViewModel(IRedisService redis, MainWindowViewModel shell, string connectionId) : base(redis, shell, connectionId)
    {
        _readOnly = redis.IsReadOnly(connectionId);

        if (_readOnly)
        {
            PublishResult = "Read-only connection: publishing is off.";
        }

        _flushTimer.Tick += (_, _) => Flush();
        _flushTimer.Start();

        UpdateStats();
        _ = LoadChannels();
    }

    /// <summary>JSON is indented so it can be read; anything else is shown as it is.</summary>
    public static string Format(string text)
    {
        var trimmed = text.Trim();

        if (trimmed.Length < 2 || !((trimmed[0] == '{' && trimmed[^1] == '}') || (trimmed[0] == '[' && trimmed[^1] == ']')))
        {
            return text;
        }

        try
        {
            return JsonNode.Parse(trimmed)?.ToJsonString(IndentedJson) ?? text;
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static bool HasGlob(string name)
    {
        return name.IndexOfAny(['*', '?', '[']) >= 0;
    }

    partial void OnChannelChanged(string value)
    {
        IsPattern = HasGlob(value);
    }

    partial void OnSelectedMessageChanged(PubSubMessage value)
    {
        SelectedMessageText = value is null ? "" : Format(value.Text);
    }

    partial void OnSelectedChannelChanged(PubSubChannelModel value)
    {
        if (value is not null && !_loadingChannels)
        {
            PublishChannel = value.Name;
        }
    }

    partial void OnIsPausedChanged(bool value)
    {
        UpdateStats();
    }

    #region Subscriptions

    [RelayCommand]
    private Task Subscribe()
    {
        return SubscribeTo(Channel.Trim(), IsPattern);
    }

    /// <summary>Double-click on a server channel.</summary>
    [RelayCommand]
    private Task SubscribeToChannel(PubSubChannelModel channel)
    {
        return channel is null ? Task.CompletedTask : SubscribeTo(channel.Name, false);
    }

    private async Task SubscribeTo(string name, bool isPattern)
    {
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        if (Subscriptions.FirstOrDefault(s => s.Name == name && s.Subscription.IsPattern == isPattern) is { } existing)
        {
            SelectedSubscription = existing;
            return;
        }

        if (!_subscribing.Add((name, isPattern)))
        {
            return;
        }

        try
        {
            var subscription = await Redis.Subscribe(ConnectionId, name, isPattern, OnMessage);

            if (_closed)
            {
                await subscription.UnsubscribeAsync();
                return;
            }

            var row = new SubscriptionRow(subscription);
            Subscriptions.Add(row);
            SelectedSubscription = row;

            Channel = "";

            if (string.IsNullOrEmpty(PublishChannel) && !isPattern)
            {
                PublishChannel = name;
            }

            await LoadChannels();
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                await Dialogs.MessageAsync(RedisCommunicator.ErrorText(ex), MessageBoxKind.Error);
            }
        }
        finally
        {
            _subscribing.Remove((name, isPattern));
        }
    }

    private bool CanUnsubscribe()
    {
        return SelectedSubscription is not null;
    }

    [RelayCommand(CanExecute = nameof(CanUnsubscribe))]
    private async Task Unsubscribe()
    {
        if (SelectedSubscription is not { } row)
        {
            return;
        }

        try
        {
            await Redis.Unsubscribe(ConnectionId, row.Subscription);
        }
        catch (Exception ex)
        {
            // Logged by the service; the subscription is closed on our side either way.
            Debug.WriteLine(ex);
        }

        Subscriptions.Remove(row);

        if (!_closed)
        {
            await LoadChannels();
        }
    }

    /// <summary>Runs on a background thread, once per message, in order.</summary>
    private void OnMessage(PubSubMessage message)
    {
        Interlocked.Increment(ref _totalReceived);

        _incoming.Enqueue(message);

        // While paused (or the UI is busy) keep only the newest messages waiting.
        if (Interlocked.Increment(ref _incomingCount) > MaxMessages && _incoming.TryDequeue(out _))
        {
            Interlocked.Decrement(ref _incomingCount);
        }
    }

    #endregion

    #region Messages

    private void Flush()
    {
        if (_closed)
        {
            return;
        }

        UpdateRate();

        foreach (var row in Subscriptions)
        {
            row.Refresh();
        }

        if (!IsPaused && !_incoming.IsEmpty)
        {
            while (_incoming.TryDequeue(out var message))
            {
                Interlocked.Decrement(ref _incomingCount);
                Messages.Add(message);
            }

            if (Messages.Count > MaxMessages + TrimSlack)
            {
                // The Reset clears the grid's selection; keep it when the message is still listed.
                var selected = SelectedMessage;
                Messages.RemoveOldest(Messages.Count - MaxMessages);

                if (selected is not null && Messages.Contains(selected))
                {
                    SelectedMessage = selected;
                }
            }

            MessagesAdded?.Invoke();
        }

        UpdateStats();
    }

    private void UpdateRate()
    {
        var elapsed = _rateWatch.Elapsed.TotalSeconds;

        if (elapsed < 1)
        {
            return;
        }

        var total = Interlocked.Read(ref _totalReceived);
        _rate = (total - _rateTotal) / elapsed;
        _rateTotal = total;
        _rateWatch.Restart();
    }

    private void UpdateStats()
    {
        var text = $"{Interlocked.Read(ref _totalReceived):N0} received · {Messages.Count:N0} listed · {_rate:N0}/s";

        if (IsPaused)
        {
            text += $" · paused, {Volatile.Read(ref _incomingCount):N0} waiting";
        }

        Stats = text;
    }

    [RelayCommand]
    private void Clear()
    {
        while (_incoming.TryDequeue(out _))
        {
            Interlocked.Decrement(ref _incomingCount);
        }

        Messages.Clear();
        SelectedMessageText = "";
        UpdateStats();
    }

    #endregion

    #region Server channels

    [RelayCommand]
    private async Task LoadChannels()
    {
        if (_loadingChannels || _closed)
        {
            return;
        }

        _loadingChannels = true;

        try
        {
            var channels = await Redis.GetPubSubChannels(ConnectionId);
            var patterns = await Redis.GetPubSubPatternCount(ConnectionId);

            if (_closed)
            {
                return;
            }

            var focused = SelectedChannel?.Name;

            Channels.Clear();

            foreach (var channel in channels)
            {
                Channels.Add(channel);
            }

            SelectedChannel = Channels.FirstOrDefault(c => c.Name == focused);

            ChannelsInfo = $"{channels.Count:N0} {(channels.Count == 1 ? "channel" : "channels")}, " +
                           $"{patterns:N0} pattern {(patterns == 1 ? "subscription" : "subscriptions")}";
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                ChannelsInfo = "Could not list channels: " + RedisCommunicator.ErrorText(ex);
            }
        }
        finally
        {
            _loadingChannels = false;
        }
    }

    #endregion

    /// <summary>Closing the tab ends its subscriptions.</summary>
    public override void OnClosed()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _flushTimer.Stop();

        var subscriptions = Subscriptions.Select(s => s.Subscription).ToList();
        Subscriptions.Clear();

        _ = Task.Run(async () =>
        {
            foreach (var subscription in subscriptions)
            {
                try
                {
                    await Redis.Unsubscribe(ConnectionId, subscription);
                }
                catch (Exception ex)
                {
                    // The connection may be closing with the tab.
                    Debug.WriteLine(ex);
                }
            }
        });
    }

    /// <summary>Publish (Ctrl+Enter in the message box).</summary>
    [RelayCommand]
    private async Task Publish()
    {
        if (_readOnly)
        {
            return;
        }

        var channel = PublishChannel.Trim();

        if (string.IsNullOrEmpty(channel))
        {
            PublishResult = "Enter the channel to publish to.";
            return;
        }

        try
        {
            var received = await Redis.Publish(ConnectionId, channel, PublishMessage);

            if (!_closed)
            {
                PublishResult = $"{DateTime.Now:HH:mm:ss}: received by {received:N0} {(received == 1 ? "client" : "clients")}";
            }
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                PublishResult = "";
                await Dialogs.MessageAsync(RedisCommunicator.ErrorText(ex), MessageBoxKind.Error);
            }
        }
    }
}
