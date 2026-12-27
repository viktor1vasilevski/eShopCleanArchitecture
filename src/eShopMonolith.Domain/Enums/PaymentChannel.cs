namespace eShopMonolith.Domain.Enums;

/// <summary>Where the customer pays an online order. Chosen at checkout, never changed. No member uses 0.</summary>
public enum PaymentChannel
{
    /// <summary>The customer leaves the shop for the provider's page and comes back.</summary>
    ProviderPage = 1,

    /// <summary>The customer types a card on the shop's page, into the provider's fields.</summary>
    Card = 2,
}
