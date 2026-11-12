namespace eShopMonolith.Application.Requests.Review;

/// <param name="Reason">Optional; shown to the author.</param>
/// <param name="ConcurrencyToken">The version the admin was looking at (see <c>ReviewModerationItemResponse</c>).</param>
public sealed record RejectReviewRequest(string? Reason, string ConcurrencyToken);
