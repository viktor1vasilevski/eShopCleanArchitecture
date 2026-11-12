namespace eShopMonolith.Application.Responses.Product;

/// <summary>A product for drop-downs (e.g. the discount form).</summary>
public sealed record ProductOptionResponse(Guid Id, string Name, string CategoryName, bool IsActive);
