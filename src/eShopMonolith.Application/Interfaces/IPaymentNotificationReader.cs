using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Understands the messages of the provider behind <see cref="IPaymentGateway"/>.</summary>
public interface IPaymentNotificationReader
{
    /// <summary><c>false</c> when the provider is not set up to send messages: the shop then only asks.</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// The provider's reference of the payment to look at; <c>null</c> for a genuine message that asks for nothing. Fails
    /// with <see cref="PaymentErrors.NotificationNotGenuine"/> if somebody else sent it, and with
    /// <see cref="PaymentErrors.ProviderUnavailable"/> if that cannot be found out now.
    /// </summary>
    Task<Result<string?>> ReadAsync(PaymentNotification notification, CancellationToken cancellationToken = default);
}
