namespace eShopMonolith.Application.Requests.Product;

/// <summary>A change ("20 more"), not a new value: it is right whatever was sold meanwhile, so it needs no concurrency token.</summary>
public sealed record AddStockRequest(int Quantity)
{
    /// <summary>Catches a typing mistake (200000 instead of 20).</summary>
    public const int MaxQuantity = 10_000;
}
