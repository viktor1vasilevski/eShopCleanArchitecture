namespace eShopMonolith.Application.Requests.Category;

/// <summary>
/// The new name and description. <see cref="ConcurrencyToken"/> is the one read with the category: the save fails if
/// someone else changed it meanwhile (Phase 20).
/// </summary>
public sealed record UpdateCategoryRequest(string Name, string? Description, string ConcurrencyToken);
