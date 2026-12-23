namespace eShopMonolith.Application.Messaging;

/// <summary>What happened to an order, for the e-mail. No member uses 0.</summary>
public enum OrderEventType
{
    Placed = 1,
    Shipped = 2,
    Cancelled = 3,

    /// <summary>Cancelled by the shop: not paid in time.</summary>
    PaymentExpired = 4,

    /// <summary>Money that arrived after the order was cancelled goes back.</summary>
    PaymentReturned = 5,
}
