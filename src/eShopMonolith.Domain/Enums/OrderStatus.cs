namespace eShopMonolith.Domain.Enums;

/// <summary>Where an order is in its life. No member uses 0, so an unset value is never mistaken for a real one.</summary>
public enum OrderStatus
{
    /// <summary>Placed by the customer; the stock is already taken. Can still be cancelled.</summary>
    Placed = 1,

    /// <summary>Handed to the courier. Can no longer be cancelled.</summary>
    Shipped = 2,

    /// <summary>Received (and paid on delivery). Final.</summary>
    Delivered = 3,

    /// <summary>Cancelled before shipping; the stock was given back. Final.</summary>
    Cancelled = 4,
}
