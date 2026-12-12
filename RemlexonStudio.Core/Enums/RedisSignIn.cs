namespace RemlexonStudio.Core.Enums;

/// <summary>How a connection signs in to Redis.</summary>
public enum RedisSignIn
{
    /// <summary>The connection's user name (optional) and password.</summary>
    Password,

    /// <summary>A Microsoft Entra ID token: Azure Cache for Redis, Azure Managed Redis.</summary>
    EntraId,

    /// <summary>An IAM token: Amazon ElastiCache, MemoryDB.</summary>
    AwsIam
}
