namespace eShopMonolith.Application.Responses.Assistant;

/// <summary>What the assistant's model learns about a product: what a visitor sees on the shop page.</summary>
/// <param name="Price">What the customer pays today, after the best discount.</param>
public sealed record AssistantProduct(
    Guid Id,
    string Name,
    string Category,
    string? Description,
    decimal Price,
    bool IsInStock,
    double? RatingAverage);
