using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace eShopMonolith.Infrastructure.Extensions;

/// <summary>The one place that decides how the app signs in to Azure (Key Vault, Blob Storage, e-mail, telemetry).</summary>
public static class AzureCredentialExtensions
{
    /// <summary>Set by Bicep in App Service: the client id of the app's user-assigned managed identity.</summary>
    public const string ManagedIdentityClientIdKey = "AZURE_CLIENT_ID";

    /// <summary>
    /// In Azure (<see cref="ManagedIdentityClientIdKey"/> is set): <see cref="ManagedIdentityCredential"/> for exactly
    /// that identity – Microsoft's guidance for production: no walk through the credential chain on a cold start, and
    /// no chance of signing in with something else that happens to be on the machine. Locally: <see cref="DefaultAzureCredential"/>
    /// (your <c>az login</c> or Visual Studio account). So do not set <c>AZURE_CLIENT_ID</c> on your own machine.
    /// </summary>
    public static TokenCredential CreateAzureCredential(this IConfiguration configuration) =>
        configuration[ManagedIdentityClientIdKey] is { Length: > 0 } clientId
            ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
            : new DefaultAzureCredential();
}
