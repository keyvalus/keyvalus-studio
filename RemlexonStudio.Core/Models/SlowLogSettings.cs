namespace RemlexonStudio.Core.Models;

/// <summary>The slow log settings: what gets recorded and how much is kept.</summary>
public sealed class SlowLogSettings
{
    /// <summary>slowlog-log-slower-than, in microseconds. Negative turns the log-off, 0 logs every command.</summary>
    public long? SlowerThanMicroseconds { get; init; }

    /// <summary>slowlog-max-len: how many entries the server keeps.</summary>
    public long? MaxLength { get; init; }

    /// <summary>SLOWLOG LEN: how many entries the server holds now.</summary>
    public long Length { get; init; }
}
