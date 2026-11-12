using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Review;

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
