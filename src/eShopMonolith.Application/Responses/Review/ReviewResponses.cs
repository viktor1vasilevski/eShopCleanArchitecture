using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Review;

/// <summary>An approved review as the shop shows it. <see cref="AuthorName"/> is the customer's current display name.</summary>
public sealed record ReviewResponse(
    Guid Id,
    string AuthorName,
    int Rating,
    string? Title,
    string Text,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>A review as its author sees it, including the status and why it was rejected.</summary>
public sealed record MyReviewResponse(
    Guid Id,
    Guid ProductId,
    string ProductName,
    int Rating,
    string? Title,
    string Text,
    ReviewStatus Status,
    string? RejectionReason,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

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
