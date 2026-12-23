using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Sends money back. The payment itself is the to-do list (<see cref="PaymentStatus.RefundPending"/>, saved with the
/// cancel), so whoever asked may ignore a failure: <see cref="PaymentProcessor"/> tries again.
/// </summary>
internal sealed partial class PaymentRefunder(
    IOrderRepository orders,
    IPaymentGateway gateway,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ShopMetrics metrics,
    ILogger<PaymentRefunder> logger)
{
    /// <summary>Does nothing if no refund is waiting. Call it outside a transaction: it waits for the provider.</summary>
    public async Task<Result> RefundAsync(Guid orderId, CancellationToken cancellationToken)
    {
        if (!gateway.IsEnabled)
            return Result.Failure(PaymentErrors.NotAvailable);

        var refund = await orders.FirstOrDefaultAsync(
            o => new PaymentRefund(o.Payment!.Id, o.Payment.CaptureReference!, o.Payment.Amount, o.Payment.Currency),
            o => o.Id == orderId && o.Payment != null
                && o.Payment.Status == PaymentStatus.RefundPending && o.Payment.Provider == gateway.Provider,
            cancellationToken);
        if (refund is null)
            return Result.Success();

        // CancellationToken.None from here on: a closed browser must not stop us from writing down what happened.
        var answer = await gateway.RefundAsync(refund, CancellationToken.None);
        if (answer.IsFailure)
        {
            LogNoRefundYet(orderId, answer.Error.Code);
            return Result.Failure(answer.Error);
        }

        return answer.Value == RefundOutcome.Pending ? Result.Success() : await RecordAsync(orderId, answer.Value);
    }

    private async Task<Result> RecordAsync(Guid orderId, RefundOutcome outcome)
    {
        var marked = false;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            marked = false;
            var order = await orders.GetWithPaymentAsync(orderId, ct);
            // The provider refunds once, so another instance may have asked at the same time and written it down first.
            if (order?.Payment is not { Status: PaymentStatus.RefundPending } payment)
                return Result.Success();

            var changed = DomainResult.Try(() => Mark(payment, outcome));
            if (changed.IsFailure)
                return changed;

            marked = true;
            return await unitOfWork.SaveChangesAsync(ct);
        }, isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId && o.Payment!.Status != PaymentStatus.RefundPending, ct), cancellationToken: CancellationToken.None);
        if (saved.IsFailure)
        {
            LogNotRecorded(orderId, saved.Error.Code);
            return saved;
        }

        if (!marked)
            return saved;

        if (outcome == RefundOutcome.Refunded)
        {
            LogRefunded(orderId);
            metrics.PaymentFinished(PaymentOutcomes.Refunded);
        }
        else
        {
            LogRefused(orderId);
            metrics.PaymentFinished(PaymentOutcomes.RefundFailed);
        }

        return saved;
    }

    private void Mark(Payment payment, RefundOutcome outcome)
    {
        if (outcome == RefundOutcome.Refunded)
            payment.MarkRefunded(timeProvider.GetUtcNow().UtcDateTime);
        else
            payment.MarkRefundFailed();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The payment of order {OrderId} was refunded.")]
    private partial void LogRefunded(Guid orderId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The refund of order {OrderId} was not confirmed ({Error}); it will be asked for again.")]
    private partial void LogNoRefundYet(Guid orderId, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The refund of order {OrderId} was not written down ({Error}); it will be asked for again.")]
    private partial void LogNotRecorded(Guid orderId, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "The provider refused the refund of order {OrderId}: the money must be sent back by hand.")]
    private partial void LogRefused(Guid orderId);
}
