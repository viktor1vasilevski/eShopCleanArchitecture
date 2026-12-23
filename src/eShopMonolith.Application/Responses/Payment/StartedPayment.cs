namespace eShopMonolith.Application.Responses.Payment;

/// <param name="ApprovalUrl">Whoever has it can pay: never log it.</param>
public sealed record StartedPayment(string ProviderReference, string ApprovalUrl)
{
    public override string ToString() => ProviderReference;
}
