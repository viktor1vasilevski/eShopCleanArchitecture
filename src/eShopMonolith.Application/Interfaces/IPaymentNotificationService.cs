using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The payment provider tells the shop that something happened. Anybody can call this.</summary>
public interface IPaymentNotificationService
{
    bool IsAvailable { get; }

    /// <summary>
    /// Success = the provider need not send it again, also when there was nothing to do.
    /// <see cref="PaymentErrors.NotificationNotGenuine"/> = not from the provider. Any other failure = send it again later.
    /// </summary>
    Task<Result> HandleAsync(PaymentNotification notification, CancellationToken cancellationToken = default);
}
