using eShopMonolith.Infrastructure.Extensions;

namespace eShopMonolith.Web.Extensions;

public static class KeyVaultExtensions
{
    /// <summary>
    /// Only when <c>KeyVault:Uri</c> is set (Azure). Secret names use "--" for ":" (Seed--Admin--Password).
    /// </summary>
    public static ConfigurationManager AddKeyVaultIfConfigured(this ConfigurationManager configuration)
    {
        var keyVaultUri = configuration["KeyVault:Uri"];
        if (!string.IsNullOrWhiteSpace(keyVaultUri))
        {
            // The managed identity in App Service, `az login` locally (AzureCredentialExtensions).
            configuration.AddAzureKeyVault(new Uri(keyVaultUri), configuration.CreateAzureCredential());
        }

        return configuration;
    }
}
