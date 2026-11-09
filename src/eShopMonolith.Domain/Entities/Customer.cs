using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// A shop customer: the domain side of a registered account. Sign-in data (e-mail, password) stays in ASP.NET Core
/// Identity in Infrastructure; this entity holds what the shop needs and is what reviews (and later orders) point to.
/// The admin is not a customer.
/// </summary>
public sealed class Customer : Entity
{
    /// <summary>ASP.NET Core Identity's user id column size.</summary>
    public const int UserIdMaxLength = 450;

    /// <summary>The Identity user this customer belongs to (one to one, enforced by a unique foreign key).</summary>
    public string UserId { get; private set; } = null!;

    /// <summary>The public name, shown next to reviews. Stored once: every review shows the current name.</summary>
    public DisplayName DisplayName { get; private set; } = null!;

    // For EF Core only.
    private Customer() { }

    public static Customer Create(string userId, string displayName)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new DomainException(DomainErrorCodes.CustomerUserRequired, "The customer's user account is required.");

        var customer = new Customer { UserId = userId };
        customer.Rename(displayName);
        return customer;
    }

    public void Rename(string displayName) => DisplayName = DisplayName.Create(displayName);
}
