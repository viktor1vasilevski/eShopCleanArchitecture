using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Order;

public sealed record OrderDetailsResponse(
    Guid Id,
    string Number,
    DateTime PlacedAtUtc,
    DateTime? UpdatedAtUtc,
    OrderStatus Status,
    decimal Total,
    string? CustomerUserId,
    DeliveryAddressResponse DeliveryAddress,
    IReadOnlyList<OrderLineResponse> Lines,
    PaymentMethod PaymentMethod,
    OrderPaymentResponse? Payment)
{
    public bool CanBeCancelled => Status is OrderStatus.AwaitingPayment or OrderStatus.Placed;

    /// <summary>The lines at list prices, before discounts.</summary>
    public decimal Subtotal => Lines.Sum(l => l.ListLineTotal);

    public decimal DiscountTotal => Subtotal - Total;
}
