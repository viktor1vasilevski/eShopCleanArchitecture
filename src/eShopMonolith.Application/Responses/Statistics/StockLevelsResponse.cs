namespace eShopMonolith.Application.Responses.Statistics;

/// <summary>Products visible in the shop, by how many are left.</summary>
public sealed record StockLevelsResponse(int InStock, int Low, int OutOfStock)
{
    /// <summary>At most this many left (and more than 0) is low.</summary>
    public const int LowStockLimit = 5;

    public int Total => InStock + Low + OutOfStock;
}
