using StackExchange.Redis;

namespace RemlexonStudio.Core.ImportExport;

/// <summary>What the "#RemlexonStudio" row at the top of an export file records.</summary>
public sealed record ExportMarker(RedisType Type, string KeyName);
