namespace eShopMonolith.Application.Requests.Category;

/// <summary><see cref="ConcurrencyToken"/>: the one read with the category; the save fails if it changed meanwhile.</summary>
public sealed record UpdateCategoryRequest(string Name, string? Description, string ConcurrencyToken);
