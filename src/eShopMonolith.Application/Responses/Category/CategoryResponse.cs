namespace eShopMonolith.Application.Responses.Category;

/// <summary>One category for editing. <see cref="ConcurrencyToken"/> goes back with the change (Phase 20).</summary>
public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string? Description,
    int ProductCount,
    string ConcurrencyToken,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
