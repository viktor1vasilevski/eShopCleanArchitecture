namespace eShopMonolith.Application.Responses.Payment;

public enum ProviderPaymentStatus
{
    /// <summary>No money was taken and none can be now: not approved, or no longer known.</summary>
    NotPaid = 1,

    /// <summary>The customer agreed; the money can be taken.</summary>
    Approved = 2,

    /// <summary>Taken, but the provider still checks it.</summary>
    Pending = 3,

    Completed = 4,

    /// <summary>The bank declined the card. This purchase can never be paid: another card needs a new one.</summary>
    Declined = 5,
}
