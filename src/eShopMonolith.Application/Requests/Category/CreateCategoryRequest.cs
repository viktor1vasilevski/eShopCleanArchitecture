namespace eShopMonolith.Application.Requests.Category;

public sealed record CreateCategoryRequest(string Name, string? Description);
