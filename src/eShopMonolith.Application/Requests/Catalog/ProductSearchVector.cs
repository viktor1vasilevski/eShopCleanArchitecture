namespace eShopMonolith.Application.Requests.Catalog;

/// <param name="Text">The text <paramref name="Vector"/> was made from; a different text later means the vector is stale.</param>
public sealed record ProductSearchVector(Guid ProductId, string Text, float[] Vector);
