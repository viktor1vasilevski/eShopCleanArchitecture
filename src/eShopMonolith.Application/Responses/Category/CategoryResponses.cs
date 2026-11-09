namespace eShopMonolith.Application.Responses.Category;

public sealed record CategoryListItemResponse(Guid Id, string Name, string? Description, int ProductCount);

/// <summary>A category for drop-downs and filters.</summary>
public sealed record CategoryOptionResponse(Guid Id, string Name);

public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string? Description,
    int ProductCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
