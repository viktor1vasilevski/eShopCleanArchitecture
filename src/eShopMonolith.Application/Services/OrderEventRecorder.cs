using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Turns "something happened to an order" into an outbox message. The caller saves it with the order change (same unit
/// of work): an order is never saved without its e-mail, and no e-mail exists for an order that was not saved.
/// </summary>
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
            type, order.Id, order.Number, contact.Email, contact.DisplayName, order.Total, occurredAtUtc);

        outbox.Add(OutboxMessage.Create(OrderEventMessage.MessageType, message.Serialize(), customerId, occurredAtUtc));
    }
}
