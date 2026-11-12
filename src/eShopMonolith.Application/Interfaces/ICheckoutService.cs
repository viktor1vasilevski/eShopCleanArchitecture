using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Turns the customer's basket into an order.</summary>
public interface ICheckoutService
{
    /// <summary>
    /// Takes the stock, places the order with the current prices and empties the basket – <b>one transaction</b>.
    /// Returns the new order's id. If it fails, nothing is changed.
    /// </summary>
    Task<Result<Guid>> PlaceOrderAsync(string userId, CheckoutRequest request, CancellationToken cancellationToken = default);
}
