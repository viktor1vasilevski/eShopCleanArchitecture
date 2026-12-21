using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace eShopMonolith.Infrastructure.Extensions;

/// <summary>
/// The one place that decides how the app signs in to Azure (Key Vault, Blob Storage, e-mail, telemetry, Azure OpenAI).
/// </summary>
public static class AzureCredentialExtensions
{
    /// <summary>Set by Bicep in App Service: the client id of the app's user-assigned managed identity.</summary>
    public const string ManagedIdentityClientIdKey = "AZURE_CLIENT_ID";

    /// <summary>
    /// Azure: <see cref="ManagedIdentityCredential"/> for exactly that identity (no credential chain on a cold start).
    /// Locally: your own sign-in (Visual Studio, <c>az login</c>…), so do not set <c>AZURE_CLIENT_ID</c> on your machine.
    /// </summary>
    public static TokenCredential CreateAzureCredential(this IConfiguration configuration) =>
        configuration[ManagedIdentityClientIdKey] is { Length: > 0 } clientId
            ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
            // A developer machine has no managed identity, and the failed probe of its address would end the chain
            // before az login is tried.
            : new DefaultAzureCredential(new DefaultAzureCredentialOptions { ExcludeManagedIdentityCredential = true });
}
