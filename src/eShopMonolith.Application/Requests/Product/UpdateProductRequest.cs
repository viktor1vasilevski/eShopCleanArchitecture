namespace eShopMonolith.Application.Requests.Product;

/// <param name="ConcurrencyToken">
/// Read when the form was opened: the update fails instead of overwriting someone else's change.
/// </param>
/// <param name="StagedImageId">
/// An image kept by <c>IProductImageService.StageAsync</c>; it replaces the current one and wins over
/// <paramref name="RemoveImage"/>.
/// </param>
public sealed record UpdateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId,
    string ConcurrencyToken,
    Guid? StagedImageId = null,
    bool RemoveImage = false);
