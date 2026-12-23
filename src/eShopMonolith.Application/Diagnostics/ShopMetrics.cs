using System.Diagnostics.Metrics;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Diagnostics;

/// <summary>
/// Through <see cref="IMeterFactory"/>, so each test's container has its own meter. Few instruments, many tags:
/// "orders by status" is one counter with a <c>status</c> tag.
/// </summary>
public sealed class ShopMetrics
{
    private readonly Counter<long> _ordersPlaced;
    private readonly Counter<long> _orderStatusChanges;
    private readonly Counter<long> _payments;
    private readonly Counter<long> _outboxMessages;
    private readonly Counter<long> _semanticSearches;
    private readonly Counter<long> _assistantMessages;
    private readonly Histogram<long> _assistantTokens;

    public ShopMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(ShopTelemetry.Name);

        _ordersPlaced = meter.CreateCounter<long>(
            "shop.orders.placed", unit: "{order}", description: "Orders placed by customers; an online order counts once it is paid.");
        _orderStatusChanges = meter.CreateCounter<long>(
            "shop.orders.status_changes", unit: "{order}", description: "Orders shipped, delivered or cancelled, by status and by who changed them.");
        _payments = meter.CreateCounter<long>(
            "shop.payments", unit: "{payment}", description: "Online payments, by outcome (completed, expired, refunded, refund_failed).");
        _outboxMessages = meter.CreateCounter<long>(
            "shop.outbox.messages", unit: "{message}", description: "Outbox messages handled, by outcome (sent, retry, given_up, skipped).");
        _semanticSearches = meter.CreateCounter<long>(
            "shop.search.semantic", unit: "{search}", description: "Shop searches with a text, by whether their meaning was used (used, skipped, failed).");
        _assistantMessages = meter.CreateCounter<long>(
            "shop.assistant.messages", unit: "{message}", description: "Messages to the shopping assistant, by outcome (answered, filtered, limited, failed).");
        _assistantTokens = meter.CreateHistogram<long>(
            "shop.assistant.tokens", unit: "{token}", description: "Tokens one answered message used, by direction (input, output): what the assistant costs.");
    }

    public void OrderPlaced() => _ordersPlaced.Add(1);

    public void OrderStatusChanged(OrderStatus status, string changedBy) =>
        _orderStatusChanges.Add(1,
            new KeyValuePair<string, object?>("status", status.ToString().ToLowerInvariant()),
            new KeyValuePair<string, object?>("changed_by", changedBy));

    public void PaymentFinished(string outcome) =>
        _payments.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    public void OutboxMessageHandled(string outcome) =>
        _outboxMessages.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    public void SemanticSearch(string outcome) =>
        _semanticSearches.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    public void AssistantMessage(string outcome) =>
        _assistantMessages.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    public void AssistantTokens(long input, long output)
    {
        _assistantTokens.Record(input, new KeyValuePair<string, object?>("direction", "input"));
        _assistantTokens.Record(output, new KeyValuePair<string, object?>("direction", "output"));
    }
}
