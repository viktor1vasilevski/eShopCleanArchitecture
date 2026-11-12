namespace eShopMonolith.Application.Responses.Product;

/// <summary>Counters for the admin dashboard.</summary>
public sealed record CatalogStatsResponse(int CategoryCount, int ProductCount, int ActiveProductCount)
{
    public int HiddenProductCount => ProductCount - ActiveProductCount;
}
