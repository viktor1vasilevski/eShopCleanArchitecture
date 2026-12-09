using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>Sign-in data only; what the shop knows about a customer is the domain's <c>Customer</c>.</summary>
public sealed class AppUser : IdentityUser
{
    /// <summary>When the account was created (UTC).</summary>
    public DateTime RegisteredAtUtc { get; set; }
}
