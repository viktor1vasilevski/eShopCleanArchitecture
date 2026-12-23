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
