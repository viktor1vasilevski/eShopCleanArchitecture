namespace eShopMonolith.Domain.Enums;

/// <summary>Chosen at checkout, never changed. No member uses 0. Which provider: <c>Payment.Provider</c>.</summary>
public enum PaymentMethod
{
    /// <summary>Cash to the courier: the shop records no payment.</summary>
    OnDelivery = 1,

    /// <summary>Before shipping, through a payment provider.</summary>
    Online = 2,
}
