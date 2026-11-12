using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Review;

/// <summary>A review in the admin's moderation list.</summary>
/// <param name="ConcurrencyToken">Opaque; send it back with approve/reject so an edit made in the meantime is not approved unseen.</param>
public sealed record ReviewModerationItemResponse(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string AuthorName,
    int Rating,
    string? Title,
    string Text,
    ReviewStatus Status,
    string? RejectionReason,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string ConcurrencyToken);
