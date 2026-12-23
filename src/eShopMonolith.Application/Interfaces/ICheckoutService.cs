using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

public interface ICheckoutService
{
    /// <summary>Stock, order and basket in <b>one transaction</b>: a failure changes nothing. An online order
    /// then waits for its payment (<see cref="IPaymentService.StartAsync"/>).</summary>
    Task<Result<Guid>> PlaceOrderAsync(string userId, CheckoutRequest request, CancellationToken cancellationToken = default);
}
