namespace eShopMonolith.Application.Messaging;

/// <summary>What happened to an order, for the e-mail. No member uses 0.</summary>
public enum OrderEventType
{
    Placed = 1,
    Shipped = 2,
    Cancelled = 3,
}
