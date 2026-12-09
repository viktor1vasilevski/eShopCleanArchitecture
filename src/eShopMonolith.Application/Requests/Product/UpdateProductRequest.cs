namespace eShopMonolith.Application.Requests.Product;

/// <param name="ConcurrencyToken">
/// Read when the form was opened: the update fails instead of overwriting someone else's change.
/// </param>
public sealed record UpdateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId,
    string ConcurrencyToken);
