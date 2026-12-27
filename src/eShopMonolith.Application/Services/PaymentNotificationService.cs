using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The message only names a payment; what happened to it, the provider is asked, exactly as when the customer comes back.
/// So a repeated, late or mixed-up message does no harm.
/// </summary>
internal sealed partial class PaymentNotificationService(
    IPaymentNotificationReader reader,
    IOrderRepository orders,
    IPaymentGateway gateway,
    PaymentCollector collector,
    ILogger<PaymentNotificationService> logger) : IPaymentNotificationService
{
    public bool IsAvailable => reader.IsEnabled;

    public async Task<Result> HandleAsync(PaymentNotification notification, CancellationToken cancellationToken = default)
    {
        if (!reader.IsEnabled)
            return Result.Failure(PaymentErrors.NotAvailable);

        // Before the database: a stranger must not be able to wake it.
        var read = await reader.ReadAsync(notification, cancellationToken);
        if (read.IsFailure)
            return Result.Failure(read.Error);
        if (read.Value is not { } reference)
            return Result.Success();

        var order = await orders.FirstOrDefaultAsync(
            o => new { o.Id, o.Status, PaymentStatus = o.Payment!.Status },
            o => o.Payment != null && o.Payment.Provider == gateway.Provider && o.Payment.ProviderReference == reference,
            cancellationToken);
        if (order is null)
        {
            // Another shop with the same keys, e.g. the one on the developer's computer.
            LogUnknown(reference);
            return Result.Success();
        }

        if (order.PaymentStatus != PaymentStatus.Started)
            return Result.Success();

        var paid = await collector.CollectAsync(
            order.Id, reference, mayTake: order.Status == OrderStatus.AwaitingPayment, cancellationToken);
        if (paid.IsSuccess || IsAnswer(paid.Error))
            return Result.Success();

        LogNotHandled(order.Id, paid.Error.Code);
        return paid;
    }

    /// <summary>The provider's word on this payment: the same message again would not change it.</summary>
    private static bool IsAnswer(Error error) =>
        error == PaymentErrors.NotPaid || error == PaymentErrors.Pending || error == PaymentErrors.OrderCancelled
        || error == PaymentErrors.CardDeclined || error == PaymentErrors.TooManyDeclinedCards
        || error == PaymentErrors.AmountMismatch || error == PaymentErrors.ProviderRejected;

    [LoggerMessage(Level = LogLevel.Information, Message = "The payment provider reported a payment this shop does not know: {Reference}.")]
    private partial void LogUnknown(string reference);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A message about the payment of order {OrderId} was not handled ({Error}); the provider is asked to send it again.")]
    private partial void LogNotHandled(Guid orderId, string error);
}
