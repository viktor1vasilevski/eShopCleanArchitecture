namespace eShopMonolith.Application.Responses.Catalog;

/// <summary>A product and the text its vector is made from. Settable properties, so EF Core can filter on them.</summary>
public sealed record ProductSearchSource
{
    public required Guid ProductId { get; init; }

    public required string Text { get; init; }
}
