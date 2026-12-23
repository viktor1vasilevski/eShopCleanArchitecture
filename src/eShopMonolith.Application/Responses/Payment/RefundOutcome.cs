namespace eShopMonolith.Application.Responses.Payment;

public enum RefundOutcome
{
    Refunded = 1,

    /// <summary>On its way; ask again later.</summary>
    Pending = 2,

    /// <summary>The provider will not do it: a person has to.</summary>
    Refused = 3,
}
