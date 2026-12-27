using eShopMonolith.Application.Responses.Payment;

namespace eShopMonolith.Web.Models.Payments;

/// <summary>No address and no products: the provider's script can read whatever is on the page.</summary>
public sealed class CardPaymentViewModel
{
    public required Guid OrderId { get; init; }

    public required string OrderNumber { get; init; }

    public required decimal Total { get; init; }

    public required string Provider { get; init; }

    public required CardFields Fields { get; init; }
}