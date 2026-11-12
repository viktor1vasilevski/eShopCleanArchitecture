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
