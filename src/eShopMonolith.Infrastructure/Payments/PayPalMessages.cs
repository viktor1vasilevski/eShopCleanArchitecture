using System.Text.Json.Serialization;

namespace eShopMonolith.Infrastructure.Payments;

// Only what the shop needs from PayPal's answers. They also contain the payer's name, e-mail and address: those are not
// read, so they cannot be stored or logged by accident.

internal sealed record PayPalToken(string? AccessToken, int ExpiresIn)
{
    public override string ToString() => nameof(PayPalToken);
}

internal sealed record PayPalOrder(
    string? Id, string? Status, IReadOnlyList<PayPalLink>? Links, IReadOnlyList<PayPalPurchaseUnit>? PurchaseUnits)
{
    public override string ToString() => $"{Id} {Status}";
}

internal sealed record PayPalLink(string? Rel, string? Href);

internal sealed record PayPalPurchaseUnit(PayPalPayments? Payments);

internal sealed record PayPalPayments(IReadOnlyList<PayPalCapture>? Captures);

internal sealed record PayPalCapture(string? Id, string? Status, PayPalMoney? Amount);

internal sealed record PayPalMoney(string? CurrencyCode, string? Value);

internal sealed record PayPalRefund(string? Status);

/// <param name="DebugId">PayPal's support asks for it.</param>
internal sealed record PayPalProblem(string? Name, string? DebugId, IReadOnlyList<PayPalProblemDetail>? Details)
{
    public string? Issue => Details is [{ Issue: { } issue }, ..] ? issue : Name;
}

internal sealed record PayPalProblemDetail(string? Issue);

/// <summary>A message PayPal sends by itself (webhook).</summary>
internal sealed record PayPalEvent(string? EventType, PayPalEventResource? Resource)
{
    public override string ToString() => EventType ?? nameof(PayPalEvent);
}

/// <param name="Id">Of the order or of the money, depending on the message.</param>
internal sealed record PayPalEventResource(string? Id, PayPalSupplementaryData? SupplementaryData);

internal sealed record PayPalSupplementaryData(PayPalRelatedIds? RelatedIds);

internal sealed record PayPalRelatedIds(string? OrderId);

/// <param name="WebhookEvent">The message itself.</param>
internal sealed record PayPalSignatureCheck(
    string AuthAlgo, string CertUrl, string TransmissionId, string TransmissionSig, string TransmissionTime, string WebhookId,
    [property: JsonConverter(typeof(RawJsonConverter))] ReadOnlyMemory<byte> WebhookEvent)
{
    public override string ToString() => nameof(PayPalSignatureCheck);
}

internal sealed record PayPalSignatureAnswer(string? VerificationStatus);
