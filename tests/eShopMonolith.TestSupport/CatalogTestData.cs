using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.TestSupport;

/// <summary>Catalog data created through the real services. Names are unique, because all tests share one database.</summary>
public static class CatalogTestData
{
    /// <summary>A unique name with a readable prefix, e.g. "Lamp 3f2a9c1b".</summary>
    public static string Unique(string prefix) => $"{prefix} {Guid.NewGuid().ToString("N")[..8]}";

    public static Task<Guid> CreateCategoryAsync(this EShopWebApplicationFactory factory, string? name = null) =>
        factory.WithServiceAsync<ICategoryService, Guid>(async service =>
        {
            var result = await service.CreateAsync(new CreateCategoryRequest(name ?? Unique("Category"), null));
            return result.IsSuccess ? result.Value : throw new InvalidOperationException(result.Error.Message);
        });

    public static Task<Guid> CreateProductAsync(
        this EShopWebApplicationFactory factory, Guid categoryId, string? name = null, decimal price = 10m, int stock = 5, bool active = true) =>
        factory.WithServiceAsync<IProductService, Guid>(async service =>
        {
            var result = await service.CreateAsync(new CreateProductRequest(name ?? Unique("Product"), null, price, stock, categoryId));
            if (result.IsFailure)
                throw new InvalidOperationException(result.Error.Message);

            if (!active)
                await service.SetActiveAsync(result.Value, isActive: false);

            return result.Value;
        });

    /// <summary>
    /// Embeds every stale product now, as the background sweep would (which may be doing the same meanwhile: then a round
    /// finds the products again and the next one finds none).
    /// </summary>
    public static async Task IndexProductSearchAsync(this EShopWebApplicationFactory factory)
    {
        for (var round = 0; round < 50; round++)
        {
            if (await factory.WithServiceAsync<IProductSearchIndexer, int>(s => s.IndexStaleAsync()) == 0)
                return;
        }

        throw new InvalidOperationException("The product search index did not settle.");
    }

    /// <summary>What a customer sees for a search, optionally in one category (to stay clear of other tests' products).</summary>
    public static Task<PagedResult<CatalogProductResponse>> SearchShopAsync(
        this EShopWebApplicationFactory factory, string search, Guid? categoryId = null, int page = 1, int pageSize = 20) =>
        factory.WithServiceAsync<ICatalogService, PagedResult<CatalogProductResponse>>(s =>
            s.GetProductsAsync(new CatalogProductListRequest { Search = search, CategoryId = categoryId, Page = page, PageSize = pageSize }));
}
