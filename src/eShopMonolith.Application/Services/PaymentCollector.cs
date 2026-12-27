using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Asks the provider, takes the money if the customer approved it, and writes it down – the same for a customer who came
/// back and for the background work, also at the same time. The provider is asked outside a transaction: a slow one must
/// not hold locks.
/// </summary>
internal sealed partial class PaymentCollector(
    IOrderRepository orders,
    IPaymentGateway gateway,
    PaymentRefunder refunder,
    OrderEventRecorder events,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ShopMetrics metrics,
    ILogger<PaymentCollector> logger)
{
    /// <summary>For a cancel, a second tab and the background work crossing with this one; the rest waits for the next round.</summary>
    private const int MaxAttempts = 3;

    /// <param name="mayTake"><c>false</c> for a cancelled order: only look whether money was taken before.</param>
    /// <returns>Success = the order is paid.</returns>
    public async Task<Result> CollectAsync(Guid orderId, string providerReference, bool mayTake, CancellationToken cancellationToken)
    {
        // Always ask first: an earlier capture may have worked although its answer never came.
        var answer = await gateway.GetAsync(providerReference, cancellationToken);

        // CancellationToken.None from here on: a closed browser must not stop us from writing down what was taken.
        if (mayTake && answer is { IsSuccess: true, Value.Status: ProviderPaymentStatus.Approved })
            answer = await gateway.CaptureAsync(providerReference, CancellationToken.None);

        if (answer.IsFailure)
        {
            LogNoAnswer(orderId, answer.Error.Code);
            return Result.Failure(answer.Error);
        }

        return answer.Value.Status switch
        {
            ProviderPaymentStatus.Completed => await RecordAsync(orderId, answer.Value),
            ProviderPaymentStatus.Pending => Result.Failure(PaymentErrors.Pending),
            ProviderPaymentStatus.Declined => await RecordDeclineAsync(orderId, providerReference),
            _ => Result.Failure(PaymentErrors.NotPaid),
        };
    }

    private async Task<Result> RecordAsync(Guid orderId, ProviderPayment money)
    {
        // The money is taken, so giving up on a conflict would be wrong.
        var (saved, change) = await RepeatOnConflictAsync(() => TryRecordAsync(orderId, money));

        if (saved.IsFailure)
        {
            LogNotRecorded(orderId, saved.Error.Code);
            return saved;
        }

        // Only once committed: a metric must not count what was rolled back, nor an alarm be raised twice.
        if (change == MoneyChange.WrongAmount)
            LogAmountMismatch(orderId, money.Amount, money.Currency);
        if (change is MoneyChange.OrderPlaced or MoneyChange.TooLate)
            metrics.PaymentFinished(PaymentOutcomes.Completed);
        if (change == MoneyChange.OrderPlaced)
            metrics.OrderPlaced();
        if (change == MoneyChange.TooLate)
        {
            LogTooLate(orderId);
            await refunder.RefundAsync(orderId, CancellationToken.None);
        }

        return change switch
        {
            MoneyChange.OrderPlaced or MoneyChange.PaidBefore => Result.Success(),
            MoneyChange.WrongAmount or MoneyChange.InReviewBefore => Result.Failure(PaymentErrors.AmountMismatch),
            _ => Result.Failure(PaymentErrors.OrderCancelled),
        };
    }

    private async Task<(Result Saved, MoneyChange Change)> TryRecordAsync(Guid orderId, ProviderPayment money)
    {
        var change = MoneyChange.PaidBefore;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var order = await orders.GetWithPaymentAsync(orderId, ct);
            if (order?.Payment is not { } payment)
                return Result.Failure(OrderErrors.NotFound);

            var isNews = payment.CaptureReference is null;
            order.ConfirmPayment(money.CaptureReference!, money.Amount, money.Currency, timeProvider.GetUtcNow().UtcDateTime);

            var isCancelled = order.Status == OrderStatus.Cancelled;
            change = (isNews, payment.Status == PaymentStatus.NeedsReview, isCancelled) switch
            {
                (true, true, _) => MoneyChange.WrongAmount,
                (false, true, _) => MoneyChange.InReviewBefore,
                (true, _, false) => MoneyChange.OrderPlaced,
                (true, _, true) => MoneyChange.TooLate,
                (false, _, false) => MoneyChange.PaidBefore,
                (false, _, true) => MoneyChange.ReturnedBefore,
            };
            if (!isNews)
                return Result.Success();

            if (change != MoneyChange.WrongAmount)
                await events.RecordAsync(order, isCancelled ? OrderEventType.PaymentReturned : OrderEventType.Placed, ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId && o.Payment!.CaptureReference != null, ct), cancellationToken: CancellationToken.None);

        return (saved, change);
    }

    private async Task<Result> RecordDeclineAsync(Guid orderId, string providerReference)
    {
        var (saved, decline) = await RepeatOnConflictAsync(() => TryRecordDeclineAsync(orderId, providerReference));
        if (saved.IsFailure)
        {
            LogDeclineNotRecorded(orderId, saved.Error.Code);
            return saved;
        }

        if (decline == DeclineChange.NotOurs)
            return Result.Failure(PaymentErrors.NotPaid);
        if (decline is DeclineChange.Counted or DeclineChange.LastCounted)
            metrics.PaymentFinished(PaymentOutcomes.Declined);

        return Result.Failure(decline is DeclineChange.LastCounted or DeclineChange.LastCountedBefore
            ? PaymentErrors.TooManyDeclinedCards
            : PaymentErrors.CardDeclined);
    }

    private async Task<(Result Saved, DeclineChange Change)> TryRecordDeclineAsync(Guid orderId, string providerReference)
    {
        var change = DeclineChange.NotOurs;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            change = DeclineChange.NotOurs;
            var order = await orders.GetWithPaymentAsync(orderId, ct);
            if (order?.Payment is not { } payment)
                return Result.Failure(OrderErrors.NotFound);
            if (payment.Channel != PaymentChannel.Card)
                return Result.Success();

            var isNews = payment.RecordDecline(providerReference);
            change = (isNews, payment.AcceptsAnotherCard) switch
            {
                (true, true) => DeclineChange.Counted,
                (true, false) => DeclineChange.LastCounted,
                (false, true) => DeclineChange.CountedBefore,
                (false, false) => DeclineChange.LastCountedBefore,
            };
            return isNews ? await unitOfWork.SaveChangesAsync(ct) : Result.Success();
        }, isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId && o.Payment!.ProviderReference != providerReference, ct), cancellationToken: CancellationToken.None);

        return (saved, change);
    }

    /// <summary>After a conflict the work reads again what the other one saved.</summary>
    private static async Task<(Result Saved, T Change)> RepeatOnConflictAsync<T>(Func<Task<(Result Saved, T Change)>> work)
    {
        var (saved, change) = await work();
        for (var attempt = 2; attempt <= MaxAttempts && saved.Error == CommonErrors.ConcurrencyConflict; attempt++)
            (saved, change) = await work();

        return (saved, change);
    }

    private enum DeclineChange
    {
        /// <summary>On the provider's page: there the provider asks for another card itself.</summary>
        NotOurs = 1,
        Counted = 2,
        CountedBefore = 3,

        /// <summary>The order takes no more cards.</summary>
        LastCounted = 4,
        LastCountedBefore = 5,
    }

    private enum MoneyChange
    {
        OrderPlaced = 1,
        PaidBefore = 2,

        /// <summary>The order was cancelled meanwhile: the money goes back.</summary>
        TooLate = 3,
        ReturnedBefore = 4,

        /// <summary>Not the order's amount: a person decides.</summary>
        WrongAmount = 5,
        InReviewBefore = 6,
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The provider gave no usable answer about the payment of order {OrderId} ({Error}).")]
    private partial void LogNoAnswer(Guid orderId, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The payment of order {OrderId} was not written down ({Error}); the next round finds it.")]
    private partial void LogNotRecorded(Guid orderId, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The declined card of order {OrderId} was not written down ({Error}); the next question finds it.")]
    private partial void LogDeclineNotRecorded(Guid orderId, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "The payment of order {OrderId} arrived after the order was cancelled; it is sent back.")]
    private partial void LogTooLate(Guid orderId);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "The payment of order {OrderId} is not the amount of the order: the provider took {Amount} {Currency}. The order stays unpaid until a person looks at it.")]
    private partial void LogAmountMismatch(Guid orderId, decimal amount, string currency);
}
