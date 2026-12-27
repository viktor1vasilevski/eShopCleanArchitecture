using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Settings;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The provider is always asked before an order is cancelled: the money may have been taken without us hearing of it. No
/// answer, no cancel. Several instances may run it at once; each step can be repeated.
/// </summary>
internal sealed partial class PaymentProcessor(
    IOrderRepository orders,
    IPaymentGateway gateway,
    PaymentCollector collector,
    PaymentRefunder refunder,
    OrderEventRecorder events,
    IUnitOfWork unitOfWork,
    PaymentSettings settings,
    TimeProvider timeProvider,
    ShopMetrics metrics,
    ILogger<PaymentProcessor> logger) : IPaymentProcessor
{
    public async Task FinishOpenAsync(CancellationToken cancellationToken = default)
    {
        if (!gateway.IsEnabled)
            return;

        // Refunds second: settling can add some.
        if (await SettleOverdueAsync(cancellationToken))
            await RepeatRefundsAsync(cancellationToken);
    }

    /// <returns><c>false</c> if the provider does not answer: asking for the rest would only cost a timeout each.</returns>
    private async Task<bool> SettleOverdueAsync(CancellationToken cancellationToken)
    {
        var overdueSince = timeProvider.GetUtcNow().UtcDateTime - settings.HoldTime;
        // Also of cancelled orders: a capture without an answer may have crossed with the cancel.
        var overdue = await orders.GetAsync(
            o => new { o.Id, o.Status, o.Payment!.ProviderReference },
            o => o.Payment != null && o.Payment.Status == PaymentStatus.Started
                && o.Payment.CreatedAtUtc <= overdueSince && o.Payment.Provider == gateway.Provider,
            cancellationToken: cancellationToken);

        foreach (var order in overdue)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Without a reference the customer was never sent to the provider.
            var paid = order.ProviderReference is null
                ? Result.Failure(PaymentErrors.NotPaid)
                : await collector.CollectAsync(
                    order.Id, order.ProviderReference, mayTake: order.Status == OrderStatus.AwaitingPayment, cancellationToken);

            if (paid.Error == PaymentErrors.ProviderUnavailable)
                return false;
            if (paid.Error == PaymentErrors.NotPaid)
                await ExpireAsync(order.Id, order.ProviderReference, cancellationToken);
            // The declined purchase was just forgotten. If the customer starts another one meanwhile, the order stays.
            if (paid.Error == PaymentErrors.CardDeclined || paid.Error == PaymentErrors.TooManyDeclinedCards)
                await ExpireAsync(order.Id, askedReference: null, cancellationToken);
        }

        return true;
    }

    private async Task RepeatRefundsAsync(CancellationToken cancellationToken)
    {
        var waiting = await orders.GetAsync(
            o => o.Id,
            o => o.Payment != null && o.Payment.Status == PaymentStatus.RefundPending && o.Payment.Provider == gateway.Provider,
            cancellationToken: cancellationToken);

        foreach (var orderId in waiting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var refunded = await refunder.RefundAsync(orderId, cancellationToken);
            if (refunded.Error == PaymentErrors.ProviderUnavailable)
                return;
        }
    }

    private async Task ExpireAsync(Guid orderId, string? askedReference, CancellationToken cancellationToken)
    {
        bool expired = false, orderCancelled = false;
        // Locks the products like every cancel, because the stock goes back.
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            expired = orderCancelled = false;
            var order = await orders.GetForCancelAsync(orderId, ct);
            // Paid, or sent to the provider, since it was asked: what it said is out of date.
            if (order?.Payment is not { Status: PaymentStatus.Started } payment || payment.ProviderReference != askedReference)
                return Result.Success();

            var wasWaiting = order.Status == OrderStatus.AwaitingPayment;
            var changed = DomainResult.Try(order.ExpirePayment);
            if (changed.IsFailure)
                return changed;

            if (wasWaiting)
                await events.RecordAsync(order, OrderEventType.PaymentExpired, ct);

            (expired, orderCancelled) = (true, wasWaiting);
            return await unitOfWork.SaveChangesAsync(ct);
        }, isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId && o.Payment!.Status != PaymentStatus.Started, ct), cancellationToken: cancellationToken);

        if (saved.IsFailure)
        {
            LogNotExpired(orderId, saved.Error.Code);
            return;
        }

        // Only once committed: a metric must not count what was rolled back.
        if (expired)
            metrics.PaymentFinished(PaymentOutcomes.Expired);
        if (orderCancelled)
        {
            LogExpired(orderId);
            metrics.OrderStatusChanged(OrderStatus.Cancelled, OrderChangedBy.System);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} was cancelled because it was not paid in time.")]
    private partial void LogExpired(Guid orderId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} was not paid, but could not be cancelled ({Error}); the next round tries again.")]
    private partial void LogNotExpired(Guid orderId, string error);
}
