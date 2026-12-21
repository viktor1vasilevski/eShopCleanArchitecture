using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.Application.Responses.Catalog;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The assistant's tools over the shop's own catalog use case, for one customer message: what a visitor can see, and
/// nothing else. It keeps every product it returned, so the answer shows only those, as cards from this request's data.
/// The model's tool calls run one after another (the database context is not shared between threads).
/// </summary>
internal sealed class AssistantTools(ICatalogService catalog) : IAssistantTools
{
    /// <summary>Candidates for the price filter, which needs the price after discount and so runs after the search.</summary>
    private const int SearchPageSize = 50;

    private readonly Dictionary<Guid, CatalogProductResponse> _shown = [];

    public IReadOnlySet<Guid> ProductsShown => _shown.Keys.ToHashSet();

    /// <summary>The card of a product a tool returned in this message; <c>null</c> for any other.</summary>
    public CatalogProductResponse? CardFor(Guid id) => _shown.GetValueOrDefault(id);

    public async Task<IReadOnlyList<AssistantProduct>> SearchProductsAsync(
        string query, Guid? categoryId, decimal? maxPrice, bool inStockOnly, CancellationToken cancellationToken = default)
    {
        var page = await catalog.GetProductsAsync(
            new CatalogProductListRequest { Search = query, CategoryId = categoryId, PageSize = SearchPageSize },
            cancellationToken);

        return page.Items
            .Where(p => maxPrice is null || p.Price.FinalPrice <= maxPrice)
            .Where(p => !inStockOnly || p.IsInStock)
            .Take(IAssistantTools.MaxSearchResults)
            .Select(Show)
            .ToList();
    }

    public async Task<AssistantProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await catalog.GetProductAsync(id, cancellationToken);
        if (result.IsFailure)
            return null;

        var d = result.Value;
        return Show(new CatalogProductResponse(
            d.Id, d.Name, d.Description, d.ListPrice, d.IsInStock, d.CategoryId, d.CategoryName, d.ImageId, d.RatingAverage,
            d.RatingCount) { Price = d.Price });
    }

    public Task<IReadOnlyList<CatalogCategoryResponse>> ListCategoriesAsync(CancellationToken cancellationToken = default) =>
        catalog.GetCategoriesAsync(cancellationToken);

    private AssistantProduct Show(CatalogProductResponse product)
    {
        _shown[product.Id] = product;
        return new AssistantProduct(
            product.Id, product.Name, product.CategoryName, product.Description, product.Price.FinalPrice, product.IsInStock,
            product.RatingAverage);
    }
}
