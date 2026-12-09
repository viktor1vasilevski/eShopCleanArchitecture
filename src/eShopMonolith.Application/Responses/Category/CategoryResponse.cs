namespace eShopMonolith.Application.Responses.Category;

/// <summary>For editing: <see cref="ConcurrencyToken"/> goes back with the change.</summary>
public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string? Description,
    int ProductCount,
    string ConcurrencyToken,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
