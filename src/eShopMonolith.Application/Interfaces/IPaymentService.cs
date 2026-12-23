using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Paying the signed-in customer's own order online. Other customers' orders are "not found".</summary>
public interface IPaymentService
{
    bool IsAvailable { get; }

    /// <summary>E.g. "PayPal".</summary>
    string Provider { get; }

    /// <summary>The provider's site; <c>null</c> when online payment is not available.</summary>
    Uri? PageOrigin { get; }

    /// <summary>Returns the provider's page where the customer approves the payment; the same page when called again.</summary>
    Task<Result<string>> StartAsync(string userId, Guid orderId, PaymentReturnLinks links, CancellationToken cancellationToken = default);

    /// <summary>
    /// The customer came back: asks the provider and takes the money. Coming back proves nothing by itself. Success = the
    /// order is paid.
    /// </summary>
    Task<Result> ConfirmAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);
}
