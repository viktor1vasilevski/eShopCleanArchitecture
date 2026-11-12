namespace eShopMonolith.Application.Responses.Product;

public sealed record ProductListItemResponse(
    Guid Id,
    string Name,
    string CategoryName,
    decimal Price,
    int Stock,
    bool IsActive,
    Guid? ImageId);
