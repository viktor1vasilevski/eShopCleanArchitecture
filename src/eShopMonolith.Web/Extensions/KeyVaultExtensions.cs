using eShopMonolith.Infrastructure.Extensions;

namespace eShopMonolith.Web.Extensions;

/// <summary>Secrets from Azure Key Vault, on top of the other configuration sources.</summary>
public static class KeyVaultExtensions
{
    /// <summary>
    /// Adds Key Vault only when <c>KeyVault:Uri</c> is set (in Azure, as an App Service setting). Locally it is absent,
    /// so User Secrets keep working. Secret names use "--" for ":" (Seed--Admin--Password -> Seed:Admin:Password).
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
