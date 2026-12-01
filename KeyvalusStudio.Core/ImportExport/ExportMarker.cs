using StackExchange.Redis;

namespace KeyvalusStudio.Core.ImportExport;

/// <summary>What the "#KeyvalusStudio" row at the top of an export file records.</summary>
public sealed record ExportMarker(RedisType Type, string KeyName);
