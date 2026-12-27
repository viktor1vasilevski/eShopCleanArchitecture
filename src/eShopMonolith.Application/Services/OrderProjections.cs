using System.Linq.Expressions;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>Projections shared by the customer's and the admin's order pages. Lines come through <c>Order.Lines</c>.</summary>
internal static class OrderProjections
{
    public static readonly Expression<Func<Order, OrderSummaryResponse>> Summary = o => new OrderSummaryResponse(
        o.Id,
        o.Number,
        o.CreatedAtUtc,
        o.Status,
        o.Total,
        o.Lines.Sum(l => l.Quantity.Value),
        o.Customer != null ? o.Customer.UserId : null,
        o.DeliveryAddress.FullName);

    public static readonly Expression<Func<Order, OrderDetailsResponse>> Details = o => new OrderDetailsResponse(
        o.Id,
        o.Number,
        o.CreatedAtUtc,
        o.UpdatedAtUtc,
        o.Status,
        o.Total,
        o.Customer != null ? o.Customer.UserId : null,
        new DeliveryAddressResponse(
            o.DeliveryAddress.FullName, o.DeliveryAddress.Street, o.DeliveryAddress.City,
            o.DeliveryAddress.PostalCode, o.DeliveryAddress.Country, o.DeliveryAddress.Phone),
        o.Lines
            .OrderBy(l => l.Id)
            .Select(l => new OrderLineResponse(
                l.ProductId, l.ProductName, l.UnitPrice.Value, l.Quantity.Value, l.ListUnitPrice.Value, l.DiscountName))
            .ToList(),
        o.PaymentMethod,
        o.Payment != null
            ? new OrderPaymentResponse(
                o.Payment.Id, o.Payment.Provider, o.Payment.Channel, o.Payment.DeclinedCards, o.Payment.Status,
                o.Payment.CaptureReference, o.Payment.CompletedAtUtc, o.Payment.RefundedAtUtc)
            : null);

    public static IOrderedQueryable<Order> NewestFirst(IQueryable<Order> query) =>
        query.OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id);
}
