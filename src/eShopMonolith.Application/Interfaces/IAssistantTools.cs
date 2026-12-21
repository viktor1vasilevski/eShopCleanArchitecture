using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.Application.Responses.Catalog;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// What the assistant's model may call: read-only, and only what a visitor can see. One instance per customer message,
/// so <see cref="ProductsShown"/> covers that message only.
/// </summary>
public interface IAssistantTools
{
    const int MaxSearchResults = 8;

    /// <summary>The shop's search (name and meaning); <paramref name="maxPrice"/> applies to the price after discount.</summary>
    Task<IReadOnlyList<AssistantProduct>> SearchProductsAsync(
        string query, Guid? categoryId, decimal? maxPrice, bool inStockOnly, CancellationToken cancellationToken = default);

    /// <summary><c>null</c> for an unknown or hidden product.</summary>
    Task<AssistantProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogCategoryResponse>> ListCategoriesAsync(CancellationToken cancellationToken = default);

    /// <summary>Every product a tool returned for this message: the only ones the answer may show.</summary>
    IReadOnlySet<Guid> ProductsShown { get; }
}
