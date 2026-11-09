using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Models.Catalog;

/// <summary>The product page: the product with its rating (one query) plus a page of approved reviews.</summary>
public sealed class ProductDetailsViewModel
{
    public required CatalogProductDetailsResponse Product { get; init; }
    public required PagedResult<ReviewResponse> Reviews { get; init; }

    /// <summary>The signed-in customer's own review (any status), or <c>null</c>.</summary>
    public MyReviewResponse? MyReview { get; init; }

    public bool IsCustomer { get; init; }
    public bool IsSignedIn { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Reviews.Page,
        TotalPages = Reviews.TotalPages,
        TotalCount = Reviews.TotalCount,
        RouteValues = new Dictionary<string, string?>(),
    };
}
