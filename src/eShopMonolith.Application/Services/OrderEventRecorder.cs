using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Services;

/// <summary>The caller saves the message with the order change: never one without the other.</summary>
internal sealed class OrderEventRecorder(
    IOutboxRepository outbox,
    ICustomerDirectory customers,
    TimeProvider timeProvider)
{
    public async Task RecordAsync(Order order, OrderEventType type, CancellationToken cancellationToken)
    {
        // Anonymised orders (deleted account) have no one to tell.
        if (order.CustomerId is not { } customerId)
            return;

        var contact = await customers.GetContactAsync(customerId, cancellationToken);
        if (contact is null)
            return;

        var occurredAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var message = new OrderEventMessage(
            type, order.Id, order.Number, contact.Email, contact.DisplayName, order.Total, occurredAtUtc, IsPaid(order),
            PaymentInReview: order.Payment is { Status: PaymentStatus.NeedsReview });

        outbox.Add(OutboxMessage.Create(OrderEventMessage.MessageType, message.Serialize(), customerId, occurredAtUtc));
    }

    /// <summary>Only paid orders get past waiting, so just a cancelled one needs its payment loaded to know.</summary>
    private static bool IsPaid(Order order) => order.PaymentMethod == PaymentMethod.Online && order.Status switch
    {
        OrderStatus.AwaitingPayment => false,
        OrderStatus.Cancelled => order.Payment is { CompletedAtUtc: not null },
        _ => true,
    };
}
