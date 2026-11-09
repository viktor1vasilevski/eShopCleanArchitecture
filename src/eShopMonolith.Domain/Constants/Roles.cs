namespace eShopMonolith.Domain.Constants;

/// <summary>Application role names. Every role listed here is created by the seeder.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";

    public static IReadOnlyList<string> All { get; } = [Admin, Customer];
}
