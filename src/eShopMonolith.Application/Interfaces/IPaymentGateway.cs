using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The provider of online payments; orders and checkout know nothing else about it. Two rules for every implementation:
/// <list type="bullet">
/// <item><b>Every call may be repeated.</b> Money is taken and returned once, and "already done" is a success.</item>
/// <item><b>A failure means "we do not know"</b>, never "it did not happen": <see cref="PaymentErrors.ProviderUnavailable"/>
/// without an answer, <see cref="PaymentErrors.ProviderRejected"/> for an answer about this payment only.</item>
/// </list>
/// </summary>
public interface IPaymentGateway
{
    /// <summary><c>false</c> when no provider is configured: online payment is not offered.</summary>
    bool IsEnabled { get; }

    /// <summary>Stored with each payment, e.g. "PayPal".</summary>
    string Provider { get; }

    /// <summary>
    /// The site where customers approve a payment. The browser is allowed to go there, so never take it from an answer.
    /// <c>null</c> when no provider is configured.
    /// </summary>
    Uri? PageOrigin { get; }

    /// <summary><c>null</c> when no provider is configured.</summary>
    CardFields? CardFields { get; }

    /// <summary>Creates the purchase. No money moves before the customer approves it on the provider's page.</summary>
    Task<Result<StartedPayment>> StartAsync(PaymentStart start, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a purchase the customer pays with a card, in the provider's fields on the shop's page. Returns the
    /// provider's id of it.
    /// </summary>
    /// <param name="attempt">1 for the first card. The same payment and attempt always mean the same purchase.</param>
    Task<Result<string>> StartCardAsync(PaymentStart start, int attempt, CancellationToken cancellationToken = default);

    Task<Result<ProviderPayment>> GetAsync(string providerReference, CancellationToken cancellationToken = default);

    /// <summary>Takes the money of an approved purchase.</summary>
    Task<Result<ProviderPayment>> CaptureAsync(string providerReference, CancellationToken cancellationToken = default);

    Task<Result<RefundOutcome>> RefundAsync(PaymentRefund refund, CancellationToken cancellationToken = default);
}
