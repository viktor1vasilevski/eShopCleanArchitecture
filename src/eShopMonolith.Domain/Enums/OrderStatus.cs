namespace eShopMonolith.Domain.Enums;

/// <summary>No member uses 0, so an unset value is never mistaken for a real one.</summary>
public enum OrderStatus
{
    /// <summary>Placed by the customer; the stock is already taken. Paid if online. Can still be cancelled.</summary>
    Placed = 1,

    /// <summary>Handed to the courier. Can no longer be cancelled.</summary>
    Shipped = 2,

    /// <summary>Received, and paid at the latest now. Final.</summary>
    Delivered = 3,

    /// <summary>Cancelled before shipping; the stock was given back. Final.</summary>
    Cancelled = 4,

    /// <summary>To be paid online: the stock is taken, but there is nothing to ship yet. The first status, added last.</summary>
    AwaitingPayment = 5,
}
