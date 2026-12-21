using eShopMonolith.Application.Responses.Catalog;

namespace eShopMonolith.Application.Responses.Assistant;

/// <summary>What the customer sees: the model's text, and cards built from the database, never from the model.</summary>
/// <param name="Text">Plain text; the page encodes it.</param>
/// <param name="RemainingToday">Messages the customer may still send today.</param>
public sealed record AssistantReply(string Text, IReadOnlyList<CatalogProductResponse> Products, int RemainingToday)
{
    /// <summary>The answer when the provider's content filter refused the message.</summary>
    public const string OnlyShopProducts = "I can only help you find products in this shop.";
}
