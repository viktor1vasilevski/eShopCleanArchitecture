using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The shop's read-only catalog. Every query filters on <see cref="Product.IsActive"/>, so a hidden product
/// can never reach a customer. The category name and the rating come through navigations in the same query –
/// eShopAzure needed a lookup into another module and a second query per page for the same page.
/// </summary>
internal sealed class CatalogService(
    IRepository<Product> products,
    IRepository<Category> categories,
    IProductPricing pricing) : ICatalogService
{
    public async Task<PagedResult<CatalogProductResponse>> GetProductsAsync(CatalogProductListRequest request, CancellationToken cancellationToken = default)
    {
        var search = request.Search;
        var categoryId = request.CategoryId;

        var page = await products.GetPagedAsync(
            request,
            p => new CatalogProductResponse(
                p.Id, p.Name.Value, p.Description, p.Price.Value, p.Stock.Value > 0, p.CategoryId, p.Category.Name.Value,
                p.Image != null ? p.Image.ImageId : null,
                p.Reviews.Where(r => r.Status == ReviewStatus.Approved).Average(r => (double?)r.Rating.Value),
                p.Reviews.Count(r => r.Status == ReviewStatus.Approved)),
            filter: p => p.IsActive
                && (search == null || p.Name.Value.Contains(search))
                && (categoryId == null || p.CategoryId == categoryId),
            orderBy: q => q.OrderBy(p => p.Name.Value).ThenBy(p => p.Id),
            cancellationToken);

        // One discount query for the whole page.
        var prices = await pricing.QuoteAsync(
            page.Items.Select(p => new ProductPriceInput(p.Id, p.CategoryId, p.ListPrice)).ToList(), cancellationToken);
        return page with { Items = page.Items.Select(p => p with { Price = prices[p.Id] }).ToList() };
    }

    public async Task<Result<CatalogProductDetailsResponse>> GetProductAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var found = await products.GetAsync(
            p => new CatalogProductDetailsResponse(
                p.Id, p.Name.Value, p.Description, p.Price.Value, p.Stock.Value, p.CategoryId, p.Category.Name.Value,
                p.Image != null ? p.Image.ImageId : null,
                p.Reviews.Where(r => r.Status == ReviewStatus.Approved).Average(r => (double?)r.Rating.Value),
                p.Reviews.Count(r => r.Status == ReviewStatus.Approved)),
            filter: p => p.Id == id && p.IsActive,
            cancellationToken: cancellationToken);

        if (found.Count == 0)
            return Result.Failure<CatalogProductDetailsResponse>(CatalogErrors.ProductNotFound);

        var product = found[0];
        var prices = await pricing.QuoteAsync([new ProductPriceInput(product.Id, product.CategoryId, product.ListPrice)], cancellationToken);
        return Result.Success(product with { Price = prices[product.Id] });
    }

    public Task<IReadOnlyList<CatalogCategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        categories.GetAsync(
            c => new CatalogCategoryResponse(c.Id, c.Name.Value, c.Description, c.Products.Count(p => p.IsActive)),
            filter: c => c.Products.Any(p => p.IsActive),
            orderBy: q => q.OrderBy(c => c.Name.Value),
            cancellationToken: cancellationToken);
}
