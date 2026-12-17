namespace eShopMonolith.Application.Requests.Product;

/// <param name="StagedImageId">An image kept by <c>IProductImageService.StageAsync</c>, saved with the product.</param>
public sealed record CreateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId,
    Guid? StagedImageId = null);
