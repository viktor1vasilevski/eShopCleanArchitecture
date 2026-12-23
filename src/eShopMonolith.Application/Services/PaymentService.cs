using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Whether an order can still be paid is decided by its status and its payment's, never by the clock: otherwise the
/// customer could read "nothing was charged" just before the background work takes the money.
/// </summary>
internal sealed class PaymentService(
    IOrderRepository orders, IPaymentGateway gateway, PaymentCollector collector, IUnitOfWork unitOfWork) : IPaymentService
{
    public bool IsAvailable => gateway.IsEnabled;

    public string Provider => gateway.Provider;

    public Uri? PageOrigin => gateway.PageOrigin;

    public async Task<Result<string>> StartAsync(
        string userId, Guid orderId, PaymentReturnLinks links, CancellationToken cancellationToken = default)
    {
        if (!gateway.IsEnabled)
            return Result.Failure<string>(PaymentErrors.NotAvailable);

        var order = await FindAsync(userId, orderId, cancellationToken);
        if (order is null)
            return Result.Failure<string>(OrderErrors.NotFound);
        if (WhyNotPayable(order.Status, order.PaymentStatus) is { } reason)
            return Result.Failure<string>(reason);
        if (order.ApprovalUrl is { } known)
            return Result.Success(known);

        var started = await gateway.StartAsync(
            new PaymentStart(order.PaymentId, order.Number, order.Amount, order.Currency, links), cancellationToken);
        if (started.IsFailure)
            return Result.Failure<string>(started.Error);

        // Saved before the customer leaves: a purchase the shop does not know could be paid and never found.
        var saved = await RecordStartAsync(orderId, started.Value.ProviderReference, started.Value.ApprovalUrl, cancellationToken);
        if (saved.IsSuccess)
            return Result.Success(started.Value.ApprovalUrl);

        // A second tab may have saved the same purchase first.
        var current = await FindAsync(userId, orderId, cancellationToken);
        if (current is not null && WhyNotPayable(current.Status, current.PaymentStatus) is { } changed)
            return Result.Failure<string>(changed);

        return current?.ApprovalUrl is { } theirs ? Result.Success(theirs) : Result.Failure<string>(saved.Error);
    }

    public async Task<Result> ConfirmAsync(string userId, Guid orderId, CancellationToken cancellationToken = default)
    {
        if (!gateway.IsEnabled)
            return Result.Failure(PaymentErrors.NotAvailable);

        var order = await FindAsync(userId, orderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderErrors.NotFound);
        if (WhyNotPayable(order.Status, order.PaymentStatus) is { } reason)
            return reason == PaymentErrors.AlreadyPaid ? Result.Success() : Result.Failure(reason);
        if (order.ProviderReference is null)
            return Result.Failure(PaymentErrors.NotPaid);

        return await collector.CollectAsync(orderId, order.ProviderReference, mayTake: true, cancellationToken);
    }

    private async Task<Result> RecordStartAsync(
        Guid orderId, string providerReference, string approvalUrl, CancellationToken cancellationToken)
    {
        var order = await orders.GetWithPaymentAsync(orderId, cancellationToken);
        if (order?.Payment is not { } payment)
            return Result.Failure(OrderErrors.NotFound);
        if (WhyNotPayable(order.Status, payment.Status) is { } reason)
            return Result.Failure(reason);

        var recorded = DomainResult.Try(() => payment.RecordStart(providerReference, approvalUrl));
        return recorded.IsSuccess ? await unitOfWork.SaveChangesAsync(cancellationToken) : recorded;
    }

    private static Error? WhyNotPayable(OrderStatus status, PaymentStatus payment) => (status, payment) switch
    {
        // First: whatever became of the order, no refund is on its way by itself.
        (_, PaymentStatus.NeedsReview) => PaymentErrors.AmountMismatch,
        (OrderStatus.AwaitingPayment, _) => null,
        (OrderStatus.Cancelled, _) => PaymentErrors.OrderCancelled,
        _ => PaymentErrors.AlreadyPaid,
    };

    private Task<PayableOrder?> FindAsync(string userId, Guid orderId, CancellationToken cancellationToken) =>
        orders.FirstOrDefaultAsync(
            o => new PayableOrder(
                o.Status, o.Payment!.Status, o.Number, o.Payment.Id, o.Payment.Amount, o.Payment.Currency, o.Payment.ProviderReference, o.Payment.ApprovalUrl),
            o => o.Id == orderId && o.Customer != null && o.Customer.UserId == userId
                && o.Payment != null && o.Payment.Provider == gateway.Provider,
            cancellationToken);

    private sealed record PayableOrder(
        OrderStatus Status, PaymentStatus PaymentStatus, string Number, Guid PaymentId, decimal Amount, string Currency,
        string? ProviderReference, string? ApprovalUrl);
}
