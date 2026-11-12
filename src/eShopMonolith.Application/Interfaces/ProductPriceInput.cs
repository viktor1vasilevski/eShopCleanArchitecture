namespace eShopMonolith.Application.Interfaces;

/// <summary>A product to price: which product, its category (for category discounts) and its catalog price.</summary>
public sealed record ProductPriceInput(Guid ProductId, Guid CategoryId, decimal ListPrice);
