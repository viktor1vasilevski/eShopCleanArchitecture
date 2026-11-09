namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>Seed:Admin</c>. Locally from User Secrets, later in Azure from Key Vault. No defaults.</summary>
public sealed class AdminSeedOptions
{
    public const string SectionName = "Seed:Admin";

    public string? Email { get; set; }
    public string? Password { get; set; }
}
