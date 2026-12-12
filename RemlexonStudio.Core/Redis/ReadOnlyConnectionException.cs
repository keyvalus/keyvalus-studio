namespace RemlexonStudio.Core.Redis;

/// <summary>A change was attempted on a connection marked read-only; nothing was sent to the server.</summary>
public sealed class ReadOnlyConnectionException(string connectionName, string command)
    : InvalidOperationException($"\"{connectionName}\" is a read-only connection, so {command} was not run.{Environment.NewLine}" +
                                "To change data on this server, turn off Read-only in the connection's Advanced settings.")
{
    public string Command { get; } = command;
}
