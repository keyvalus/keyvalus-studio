using KeyvalusStudio.Core.Redis;

namespace KeyvalusStudio.App.ViewModels;

/// <summary>
/// Base of the connection tools that open as document tabs (Server Info, Pub/Sub, Memory Analyzer,
/// Monitor), one per connection (and per mode for Server Info).
/// </summary>
public abstract class ToolDocumentViewModel(IRedisService redis, MainWindowViewModel shell, string connectionId)
    : DocumentViewModel, IConnectionDocument
{
    protected IRedisService Redis { get; } = redis;

    public MainWindowViewModel Shell { get; } = shell;

    public string ConnectionId { get; } = connectionId;

    public string ConnectionName { get; } = redis.GetConnection(connectionId).Name;

    /// <summary>What makes two tools the same tab: the type, plus the mode for Server Info.</summary>
    public virtual string ToolKey => GetType().Name;

    public override string CategoryConnectionId => ConnectionId;
}
