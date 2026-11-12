namespace eShopMonolith.Application.Responses.Category;

public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string? Description,
    int ProductCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
