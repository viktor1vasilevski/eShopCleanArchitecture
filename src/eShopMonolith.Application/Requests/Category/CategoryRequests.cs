using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Category;

/// <summary>Lists categories, optionally filtered by <see cref="PagedRequest.Search"/> on the name.</summary>
public sealed record CategoryListRequest : PagedRequest;

public sealed record CreateCategoryRequest(string Name, string? Description);

public sealed record UpdateCategoryRequest(string Name, string? Description);
