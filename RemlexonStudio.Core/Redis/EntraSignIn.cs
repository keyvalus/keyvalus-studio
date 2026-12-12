using System.Collections.Concurrent;
using Azure.Core;
using Azure.Identity;
using StackExchange.Redis;

namespace RemlexonStudio.Core.Redis;

/// <summary>
/// Microsoft Entra ID sign-in to Azure Cache for Redis and Azure Managed Redis: the connection signs in as the
/// user's own account with a token, which Microsoft.Azure.StackExchangeRedis renews before it expires (about
/// an hour) and re-authenticates open connections with.
/// </summary>
public static class EntraSignIn
{
    /// <summary>One credential per tenant and kind for the app's lifetime, so the browser asks once, not per connection.</summary>
    private static readonly ConcurrentDictionary<(string Tenant, bool AzureCli), TokenCredential> Credentials = new();

    /// <param name="tenantId">The directory to sign in to; empty for the account's home tenant.</param>
    /// <param name="azureCli">Use the account signed in with <c>az login</c> instead of a browser sign-in.</param>
    public static Task<ConfigurationOptions> ConfigureAsync(ConfigurationOptions options, string tenantId, bool azureCli)
    {
        var tenant = string.IsNullOrWhiteSpace(tenantId) ? null : tenantId.Trim();
        var credential = Credentials.GetOrAdd((tenant ?? "", azureCli), _ => Create(tenant, azureCli));

        // Sets the user name (the account's object ID) and the token as the password, and renews them.
        return options.ConfigureForAzureWithTokenCredentialAsync(credential);
    }

    private static TokenCredential Create(string tenant, bool azureCli)
    {
        if (azureCli)
        {
            return new AzureCliCredential(new AzureCliCredentialOptions { TenantId = tenant });
        }

        return new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
        {
            TenantId = tenant,
            // The browser shows the app's name on the consent and "you can close this tab" pages.
            BrowserCustomization = new BrowserCustomizationOptions
            {
                SuccessMessage = "Signed in. You can close this tab and return to Remlexon Studio."
            }
        });
    }
}
