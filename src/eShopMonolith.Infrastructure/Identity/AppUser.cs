using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// The Identity user: sign-in data only. What the shop knows about a customer (display name, reviews, later orders)
/// is the domain entity <c>Customer</c>, linked one to one by a foreign key in the same <c>AppDbContext</c>.
/// </summary>
public sealed class AppUser : IdentityUser
{
    /// <summary>When the account was created (UTC).</summary>
    public DateTime RegisteredAtUtc { get; set; }
}
