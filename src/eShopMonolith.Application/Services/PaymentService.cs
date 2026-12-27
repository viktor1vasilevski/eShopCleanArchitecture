using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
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

    public CardFields? CardFields => gateway.CardFields;

    public async Task<Result<string>> StartAsync(
        string userId, Guid orderId, PaymentReturnLinks links, CancellationToken cancellationToken = default)
    {
        var found = await FindToStartAsync(userId, orderId, PaymentChannel.ProviderPage, cancellationToken);
        if (found.IsFailure)
            return Result.Failure<string>(found.Error);
        if (found.Value.ApprovalUrl is { } known)
            return Result.Success(known);

        var started = await gateway.StartAsync(ToStart(found.Value, links), cancellationToken);
        if (started.IsFailure)
            return Result.Failure<string>(started.Error);

        return await KeepStartAsync(
            userId, orderId, PaymentChannel.ProviderPage, started.Value.ProviderReference, started.Value.ApprovalUrl, o => o.ApprovalUrl, cancellationToken);
    }

    public async Task<Result<string>> StartCardAsync(
        string userId, Guid orderId, PaymentReturnLinks links, CancellationToken cancellationToken = default)
    {
        var found = await FindToStartAsync(userId, orderId, PaymentChannel.Card, cancellationToken);
        if (found.IsFailure)
            return Result.Failure<string>(found.Error);
        if (found.Value.ProviderReference is { } known)
            return Result.Success(known);

        var started = await gateway.StartCardAsync(ToStart(found.Value, links), found.Value.DeclinedCards + 1, cancellationToken);
        if (started.IsFailure)
            return Result.Failure<string>(started.Error);

        return await KeepStartAsync(
            userId, orderId, PaymentChannel.Card, started.Value, approvalUrl: null, o => o.ProviderReference, cancellationToken);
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
            return Result.Failure(order.AcceptsAnotherCard ? PaymentErrors.NotPaid : PaymentErrors.TooManyDeclinedCards);

        return await collector.CollectAsync(orderId, order.ProviderReference, mayTake: true, cancellationToken);
    }

    private async Task<Result<PayableOrder>> FindToStartAsync(
        string userId, Guid orderId, PaymentChannel channel, CancellationToken cancellationToken)
    {
        if (!gateway.IsEnabled)
            return Result.Failure<PayableOrder>(PaymentErrors.NotAvailable);

        var order = await FindAsync(userId, orderId, cancellationToken);
        if (order is null)
            return Result.Failure<PayableOrder>(OrderErrors.NotFound);
        if (WhyNotPayable(order.Status, order.PaymentStatus) is { } reason)
            return Result.Failure<PayableOrder>(reason);
        if (order.Channel != channel)
            return Result.Failure<PayableOrder>(PaymentErrors.OtherWayToPay);

        return order.AcceptsAnotherCard ? Result.Success(order) : Result.Failure<PayableOrder>(PaymentErrors.TooManyDeclinedCards);
    }

    /// <param name="answer">What the caller needs of the purchase that was saved.</param>
    private async Task<Result<string>> KeepStartAsync(
        string userId, Guid orderId, PaymentChannel channel, string providerReference, string? approvalUrl,
        Func<PayableOrder, string?> answer, CancellationToken cancellationToken)
    {
        // Saved before the customer can pay: a purchase the shop does not know could be paid and never found.
        var saved = await RecordStartAsync(orderId, providerReference, approvalUrl, cancellationToken);
        if (saved.IsSuccess)
            return Result.Success(approvalUrl ?? providerReference);

        // A second tab may have saved the same purchase first.
        var current = await FindToStartAsync(userId, orderId, channel, cancellationToken);
        if (current.IsFailure)
            return Result.Failure<string>(current.Error);

        return answer(current.Value) is { } theirs ? Result.Success(theirs) : Result.Failure<string>(saved.Error);
    }

    private static PaymentStart ToStart(PayableOrder order, PaymentReturnLinks links) =>
        new(order.PaymentId, order.Number, order.Amount, order.Currency, links);

    private async Task<Result> RecordStartAsync(
        Guid orderId, string providerReference, string? approvalUrl, CancellationToken cancellationToken)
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
                o.Status, o.Payment!.Status, o.Number, o.Payment.Id, o.Payment.Amount, o.Payment.Currency,
                o.Payment.Channel, o.Payment.DeclinedCards, o.Payment.ProviderReference, o.Payment.ApprovalUrl),
            o => o.Id == orderId && o.Customer != null && o.Customer.UserId == userId
                && o.Payment != null && o.Payment.Provider == gateway.Provider,
            cancellationToken);

    private sealed record PayableOrder(
        OrderStatus Status, PaymentStatus PaymentStatus, string Number, Guid PaymentId, decimal Amount, string Currency,
        PaymentChannel Channel, int DeclinedCards, string? ProviderReference, string? ApprovalUrl)
    {
        public bool AcceptsAnotherCard => DeclinedCards < Payment.MaxDeclinedCards;
    }
}
