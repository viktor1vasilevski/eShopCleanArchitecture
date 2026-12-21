using System.Globalization;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.Application.Responses.Catalog;

namespace eShopMonolith.AiQualityTests;

/// <summary>
/// The assistant's tools over <see cref="QualityCatalog"/>, searching as the shop does: the name contains the query, or
/// the real model puts the product within <c>SemanticSearch:MaxDistance</c>; name matches first. Records every call.
/// </summary>
internal sealed class QualityAssistantTools(IReadOnlyList<QualityProduct> catalog) : IAssistantTools
{
    private readonly HashSet<Guid> shown = [];

    public List<string> Calls { get; } = [];

    public IReadOnlySet<Guid> ProductsShown => shown;

    public async Task<IReadOnlyList<AssistantProduct>> SearchProductsAsync(
        string query, Guid? categoryId, decimal? maxPrice, bool inStockOnly, CancellationToken cancellationToken = default)
    {
        Calls.Add($"search_products(\"{query}\", category: {categoryId?.ToString() ?? "-"}, maxPrice: {maxPrice?.ToString(CultureInfo.InvariantCulture) ?? "-"}, inStock: {inStockOnly})");

        var queryVector = (await RealModel.Embedder.Value.EmbedAsync([query], cancellationToken))[0];
        var vectors = await QualityVectors.ForAsync(catalog);

        var found = catalog
            .Select((p, i) => (Product: p, NameMatch: p.Name.Contains(query, StringComparison.OrdinalIgnoreCase),
                Distance: QualityVectors.CosineDistance(queryVector, vectors[i])))
            .Where(r => r.NameMatch || r.Distance <= RealModel.Options.MaxDistance)
            .Where(r => categoryId is null || CategoryId(r.Product.Category) == categoryId)
            .Where(r => maxPrice is null || r.Product.Price <= maxPrice)
            .OrderByDescending(r => r.NameMatch).ThenBy(r => r.Distance)
            .Take(IAssistantTools.MaxSearchResults)
            .Select(r => Show(r.Product))
            .ToList();

        Calls[^1] += $" -> {found.Count}";
        return found;
    }

    public Task<AssistantProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Calls.Add($"get_product({id})");
        var product = catalog.SingleOrDefault(p => p.Id == id);
        return Task.FromResult(product is null ? null : Show(product));
    }

    public Task<IReadOnlyList<CatalogCategoryResponse>> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("list_categories()");
        IReadOnlyList<CatalogCategoryResponse> categories = catalog
            .GroupBy(p => p.Category)
            .Select(g => new CatalogCategoryResponse(CategoryId(g.Key), g.Key, null, g.Count()))
            .ToList();
        return Task.FromResult(categories);
    }

    private AssistantProduct Show(QualityProduct product)
    {
        shown.Add(product.Id);
        return new AssistantProduct(product.Id, product.Name, product.Category, product.Description, product.Price, true, null);
    }

    private static Guid CategoryId(string category) =>
        QualityIds.For("category:" + category);
}
