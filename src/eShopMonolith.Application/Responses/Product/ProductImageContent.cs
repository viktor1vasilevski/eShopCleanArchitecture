namespace eShopMonolith.Application.Responses.Product;

/// <summary>An image file opened for reading. Whoever receives it must dispose <see cref="Content"/>.</summary>
public sealed record ProductImageContent(Stream Content, string ContentType);
