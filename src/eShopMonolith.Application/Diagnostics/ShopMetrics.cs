using System.Diagnostics.Metrics;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Diagnostics;

/// <summary>
/// The shop's business metrics. Created through <see cref="IMeterFactory"/> (the .NET 8+ pattern): the meter belongs to
/// the DI container, so each test gets its own and tests never see each other's measurements.
/// Few instruments, many dimensions (tags): "orders by status" is one counter with a <c>status</c> tag, not one
/// counter per status – a dashboard can still split or sum them.
/// </summary>
public sealed class ShopMetrics
{
    private readonly Counter<long> _ordersPlaced;
    private readonly Counter<long> _orderStatusChanges;
    private readonly Counter<long> _outboxMessages;

    public ShopMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(ShopTelemetry.Name);

        _ordersPlaced = meter.CreateCounter<long>(
            "shop.orders.placed", unit: "{order}", description: "Orders placed by customers.");
        _orderStatusChanges = meter.CreateCounter<long>(
            "shop.orders.status_changes", unit: "{order}", description: "Orders shipped, delivered or cancelled, by status and by who changed them.");
        _outboxMessages = meter.CreateCounter<long>(
            "shop.outbox.messages", unit: "{message}", description: "Outbox messages handled, by outcome (sent, retry, given_up).");
    }

    public void OrderPlaced() => _ordersPlaced.Add(1);

    public void OrderStatusChanged(OrderStatus status, string changedBy) =>
        _orderStatusChanges.Add(1,
            new KeyValuePair<string, object?>("status", status.ToString().ToLowerInvariant()),
            new KeyValuePair<string, object?>("changed_by", changedBy));

    public void OutboxMessageHandled(string outcome) =>
        _outboxMessages.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    /// <summary>Values of the <c>outcome</c> tag of <c>shop.outbox.messages</c>.</summary>
    public static class OutboxOutcomes
    {
        public const string Sent = "sent";
        public const string Retry = "retry";
        public const string GivenUp = "given_up";
    }

    /// <summary>Values of the <c>changed_by</c> tag of <c>shop.orders.status_changes</c>.</summary>
    public static class ChangedBy
    {
        public const string Customer = "customer";
        public const string Admin = "admin";
    }
}
