using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.Runtime.Credentials;

namespace KeyvalusStudio.Core.Redis;

/// <summary>
/// The password for IAM sign-in to ElastiCache or MemoryDB: a SigV4-presigned "connect" request, valid for
/// 15 minutes. Redis is then signed in to as the IAM-enabled user whose ID is the user name.
/// </summary>
/// <remarks>
/// Credentials come from the AWS SDK's usual places: a named profile in ~/.aws (access keys, a role,
/// <c>aws sso login</c>), else the environment and the default profile.
/// </remarks>
public static class AwsIamToken
{
    public const int ValidSeconds = 900;

    /// <param name="cacheName">The replication group, serverless cache or MemoryDB cluster name (not its endpoint).</param>
    /// <param name="userId">The ElastiCache / MemoryDB user ID, which IAM sign-in requires to equal the user name.</param>
    /// <param name="memoryDb">MemoryDB rather than ElastiCache.</param>
    public static async Task<string> CreateAsync(string cacheName, string userId, string region, string profile, bool serverless, bool memoryDb)
    {
        if (string.IsNullOrWhiteSpace(cacheName) || string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(region))
        {
            throw new InvalidOperationException("AWS IAM sign-in needs the cache name, the user ID and the region.");
        }

        var credentials = await GetCredentials(profile).GetCredentialsAsync();

        return Sign(cacheName.Trim().ToLowerInvariant(), userId.Trim(), region.Trim(), serverless, memoryDb ? "memorydb" : "elasticache",
            credentials.AccessKey, credentials.SecretKey, credentials.Token, DateTime.UtcNow);
    }

    private static AWSCredentials GetCredentials(string profile)
    {
        if (!string.IsNullOrWhiteSpace(profile))
        {
            if (new CredentialProfileStoreChain().TryGetAWSCredentials(profile.Trim(), out var named))
            {
                return named;
            }

            throw new InvalidOperationException($"The AWS profile \"{profile}\" was not found in ~/.aws/config or ~/.aws/credentials.");
        }

        try
        {
            return DefaultAWSCredentialsIdentityResolver.GetCredentials();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "No AWS credentials were found. Name a profile (aws configure, or aws sso login for SSO), or set AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY.", ex);
        }
    }

    /// <summary>
    /// SigV4 query signing of <c>GET http://{cacheName}/?Action=connect&amp;User={userId}</c>; the token is the
    /// signed URL without its scheme.
    /// </summary>
    public static string Sign(string cacheName, string userId, string region, bool serverless, string service,
        string accessKey, string secretKey, string sessionToken, DateTime now)
    {
        var date = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var timestamp = now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var scope = $"{date}/{region}/{service}/aws4_request";

        var query = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["Action"] = "connect",
            ["User"] = userId,
            ["X-Amz-Algorithm"] = "AWS4-HMAC-SHA256",
            ["X-Amz-Credential"] = $"{accessKey}/{scope}",
            ["X-Amz-Date"] = timestamp,
            ["X-Amz-Expires"] = ValidSeconds.ToString(CultureInfo.InvariantCulture),
            ["X-Amz-SignedHeaders"] = "host"
        };

        if (serverless)
        {
            query["ResourceType"] = "ServerlessCache";
        }

        if (!string.IsNullOrEmpty(sessionToken))
        {
            query["X-Amz-Security-Token"] = sessionToken;
        }

        var canonicalQuery = string.Join("&", query.Select(p => $"{Encode(p.Key)}={Encode(p.Value)}"));
        var canonicalRequest = $"GET\n/\n{canonicalQuery}\nhost:{cacheName}\n\nhost\n{Hex(SHA256.HashData([]))}";
        var stringToSign = $"AWS4-HMAC-SHA256\n{timestamp}\n{scope}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)))}";

        var key = Hmac(Encoding.UTF8.GetBytes("AWS4" + secretKey), date);
        key = Hmac(key, region);
        key = Hmac(key, service);
        key = Hmac(key, "aws4_request");

        var signature = Hex(Hmac(key, stringToSign));

        return $"{cacheName}/?{canonicalQuery}&X-Amz-Signature={signature}";
    }

    /// <summary>RFC 3986 encoding, as SigV4 wants: everything but A–Z a–z 0–9 - _ . ~.</summary>
    private static string Encode(string value) => Uri.EscapeDataString(value);

    private static byte[] Hmac(byte[] key, string data) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

    private static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);
}
