using System.Text.Json;
using System.Text.Json.Serialization;

namespace eShopMonolith.Application.Messaging;

/// <summary>
/// The payload of an order e-mail in the outbox. Contains the customer's e-mail address and name:
/// <see cref="ToString"/> leaves them out, so a log line can never print them.
/// </summary>
public sealed record OrderEventMessage(
    OrderEventType Type,
    Guid OrderId,
    string OrderNumber,
    string CustomerEmail,
    string CustomerName,
    decimal Total,
    DateTime OccurredAtUtc)
{
    public const string MessageType = "OrderEvent";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Reads a payload; throws <see cref="JsonException"/> if it is not one.</summary>
    public static OrderEventMessage Deserialize(string payload) =>
        JsonSerializer.Deserialize<OrderEventMessage>(payload, JsonOptions)
        ?? throw new JsonException("The payload is empty.");

    public override string ToString() => $"{Type} {OrderNumber}";
}
