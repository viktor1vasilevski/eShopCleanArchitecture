namespace eShopMonolith.Application.Responses.Product;

/// <param name="Stock">After the addition.</param>
public sealed record StockAddedResponse(string ProductName, int Stock);
