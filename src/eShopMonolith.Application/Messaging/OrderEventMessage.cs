using System.Text.Json;
using System.Text.Json.Serialization;

namespace eShopMonolith.Application.Messaging;

/// <summary>Contains the e-mail address and name: <see cref="ToString"/> leaves them out, so no log line prints them.</summary>
/// <param name="Paid">The money arrived online. Missing in messages written before online payments: <c>false</c>.</param>
/// <param name="PaymentInReview">Another amount arrived than the order's. Missing in older messages: <c>false</c>.</param>
public sealed record OrderEventMessage(
    OrderEventType Type,
    Guid OrderId,
    string OrderNumber,
    string CustomerEmail,
    string CustomerName,
    decimal Total,
    DateTime OccurredAtUtc,
    bool Paid = false,
    bool PaymentInReview = false)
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
