using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>The provider cannot send messages here, e.g. to a developer's computer.</summary>
internal sealed class DisabledPaymentNotificationReader : IPaymentNotificationReader
{
    public bool IsEnabled => false;

    public Task<Result<string?>> ReadAsync(PaymentNotification notification, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("The payment provider is not set up to send messages.");
}
