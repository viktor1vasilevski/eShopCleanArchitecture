using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Requests.Product;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>Catalog data created through the real services. Names are unique, because all tests share one database.</summary>
internal static class CatalogTestData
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
}
