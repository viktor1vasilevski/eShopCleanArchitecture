namespace eShopMonolith.Application.Requests.Review;

/// <summary>The content a customer writes; used both to create and to edit a review.</summary>
public sealed record ReviewRequest(int Rating, string? Title, string Text);
