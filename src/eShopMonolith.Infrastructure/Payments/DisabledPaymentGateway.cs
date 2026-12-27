using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>No provider configured: the shop offers only payment on delivery, so nothing calls it.</summary>
internal sealed class DisabledPaymentGateway : IPaymentGateway
{
    public bool IsEnabled => false;

    public string Provider => "None";

    public Uri? PageOrigin => null;

    public CardFields? CardFields => null;

    public Task<Result<StartedPayment>> StartAsync(PaymentStart start, CancellationToken cancellationToken = default) =>
        throw NotConfigured();

    public Task<Result<string>> StartCardAsync(PaymentStart start, int attempt, CancellationToken cancellationToken = default) =>
        throw NotConfigured();

    public Task<Result<ProviderPayment>> GetAsync(string providerReference, CancellationToken cancellationToken = default) =>
        throw NotConfigured();

    public Task<Result<ProviderPayment>> CaptureAsync(string providerReference, CancellationToken cancellationToken = default) =>
        throw NotConfigured();

    public Task<Result<RefundOutcome>> RefundAsync(PaymentRefund refund, CancellationToken cancellationToken = default) =>
        throw NotConfigured();

    private static InvalidOperationException NotConfigured() => new("No payment provider is configured.");
}
