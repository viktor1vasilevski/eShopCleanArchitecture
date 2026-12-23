namespace eShopMonolith.Application.Requests.Payment;

/// <summary>
/// A message that claims to come from the payment provider, exactly as it arrived: a single changed byte breaks its
/// signature. It can contain the buyer's name and e-mail, so never log or store it.
/// </summary>
/// <param name="Headers">Names in any case.</param>
public sealed record PaymentNotification(IReadOnlyDictionary<string, string> Headers, ReadOnlyMemory<byte> Body)
{
    public override string ToString() => $"{Body.Length} bytes";
}
