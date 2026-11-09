using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// The Identity user. It lives in the same <c>AppDbContext</c> as the shop's tables, so later entities
/// (an order's customer, a review's author) can point at it with a real navigation and foreign key.
/// </summary>
public sealed class AppUser : IdentityUser
{
    public const int DisplayNameMaxLength = 50;

    /// <summary>The customer's public name. <c>null</c> for the admin, who never writes reviews.</summary>
    public string? DisplayName { get; set; }

    /// <summary>When the account was created (UTC).</summary>
    public DateTime RegisteredAtUtc { get; set; }
}
