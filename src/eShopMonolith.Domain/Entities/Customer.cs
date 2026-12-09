using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// The shop's side of a registered account; sign-in data (e-mail, password) stays in ASP.NET Core Identity.
/// The admin is not a customer.
/// </summary>
public sealed class Customer : Entity
{
    /// <summary>ASP.NET Core Identity's user id column size.</summary>
    public const int UserIdMaxLength = 450;

    private readonly List<Order> _orders = [];
    private readonly List<Review> _reviews = [];

    /// <summary>The Identity user; one to one (a unique foreign key).</summary>
    public string UserId { get; private set; } = null!;

    /// <summary>Shown next to reviews. Stored once, so every review shows the current name.</summary>
    public DisplayName DisplayName { get; private set; } = null!;

    /// <summary>For queries; an order is created with <see cref="Order.Place"/>.</summary>
    public IReadOnlyCollection<Order> Orders => _orders.AsReadOnly();

    /// <summary>For queries; a review is created with <see cref="Review.Create"/>.</summary>
    public IReadOnlyCollection<Review> Reviews => _reviews.AsReadOnly();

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
