namespace eShopMonolith.Application.Responses.Category;

public sealed record CategoryListItemResponse(Guid Id, string Name, string? Description, int ProductCount);
