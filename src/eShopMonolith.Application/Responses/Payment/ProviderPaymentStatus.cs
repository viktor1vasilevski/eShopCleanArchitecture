namespace eShopMonolith.Application.Responses.Payment;

public enum ProviderPaymentStatus
{
    /// <summary>No money was taken and none can be: not approved, declined, or no longer known.</summary>
    NotPaid = 1,

    /// <summary>The customer agreed; the money can be taken.</summary>
    Approved = 2,

    /// <summary>Taken, but the provider still checks it.</summary>
    Pending = 3,

    Completed = 4,
}
