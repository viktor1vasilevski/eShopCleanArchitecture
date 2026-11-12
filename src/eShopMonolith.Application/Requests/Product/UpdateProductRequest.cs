namespace eShopMonolith.Application.Requests.Product;

/// <param name="ConcurrencyToken">
/// The value from <c>ProductResponse.ConcurrencyToken</c> when the edit form was opened.
/// If the product was saved by someone else since then, the update fails instead of overwriting their change.
/// </param>
public sealed record UpdateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId,
    string ConcurrencyToken);
