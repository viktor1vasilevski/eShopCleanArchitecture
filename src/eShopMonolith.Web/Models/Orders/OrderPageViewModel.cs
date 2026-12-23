using eShopMonolith.Application.Responses.Order;

namespace eShopMonolith.Web.Models.Orders;

public sealed class OrderPageViewModel
{
    public required OrderDetailsResponse Order { get; init; }

    public bool CanPay { get; init; }

    /// <summary>Afterwards the background work may cancel the order, sooner or later.</summary>
    public DateTime PayBeforeUtc { get; init; }
}
