using System.Linq.Expressions;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Every query filters on <see cref="Product.IsActive"/>, so a hidden product never reaches a customer. A search also
/// looks for the meaning of its text when a model is configured; without one, or when it fails, it searches by name
/// (<c>docs/architecture.md</c>, search by meaning).
/// </summary>
internal sealed partial class CatalogService(
    IProductRepository products,
    IRepository<Category> categories,
    IProductPricing pricing,
    ITextEmbedder embedder,
    ShopMetrics metrics,
    ILogger<CatalogService> logger) : ICatalogService
{
    /// <summary>A search box needs no more; it bounds the cost of one call.</summary>
    public const int MaxEmbeddedSearchLength = 200;

    /// <summary>Longer, and the customer gets the name matches instead of waiting.</summary>
    public static readonly TimeSpan DefaultEmbeddingTimeout = TimeSpan.FromSeconds(2);

    /// <summary><see cref="DefaultEmbeddingTimeout"/>; shorter only in tests.</summary>
    internal TimeSpan EmbeddingTimeout { get; init; } = DefaultEmbeddingTimeout;

    private static readonly Expression<Func<Product, CatalogProductResponse>> Card = p => new CatalogProductResponse(
        p.Id, p.Name.Value, p.Description, p.Price.Value, p.Stock.Value > 0, p.CategoryId, p.Category.Name.Value,
        p.Image != null ? p.Image.ImageId : null,
        p.Reviews.Where(r => r.Status == ReviewStatus.Approved).Average(r => (double?)r.Rating.Value),
        p.Reviews.Count(r => r.Status == ReviewStatus.Approved));

    public bool SearchesByMeaning => embedder.IsEnabled;

    public async Task<PagedResult<CatalogProductResponse>> GetProductsAsync(CatalogProductListRequest request, CancellationToken cancellationToken = default)
    {
        var search = request.Search;
        var categoryId = request.CategoryId;
        var queryVector = search is null ? null : await EmbedSearchAsync(search, cancellationToken);

        var page = queryVector is not null
            ? await products.SearchCatalogAsync(request, queryVector, Card, cancellationToken)
            : await products.GetPagedAsync(
                request,
                Card,
                filter: p => p.IsActive
                    && (search == null || p.Name.Value.Contains(search))
                    && (categoryId == null || p.CategoryId == categoryId),
                orderBy: q => q.OrderBy(p => p.Name.Value).ThenBy(p => p.Id),
                cancellationToken);

        var prices = await pricing.QuoteAsync(
            page.Items.Select(p => new ProductPriceInput(p.Id, p.CategoryId, p.ListPrice)).ToList(), cancellationToken);
        return page with { Items = page.Items.Select(p => p with { Price = prices[p.Id] }).ToList() };
    }

    public async Task<Result<CatalogProductDetailsResponse>> GetProductAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var product = await products.FirstOrDefaultAsync(
            p => new CatalogProductDetailsResponse(
                p.Id, p.Name.Value, p.Description, p.Price.Value, p.Stock.Value, p.CategoryId, p.Category.Name.Value,
                p.Image != null ? p.Image.ImageId : null,
                p.Reviews.Where(r => r.Status == ReviewStatus.Approved).Average(r => (double?)r.Rating.Value),
                p.Reviews.Count(r => r.Status == ReviewStatus.Approved)),
            filter: p => p.Id == id && p.IsActive,
            cancellationToken: cancellationToken);

        if (product is null)
            return Result.Failure<CatalogProductDetailsResponse>(CatalogErrors.ProductNotFound);

        var prices = await pricing.QuoteAsync([new ProductPriceInput(product.Id, product.CategoryId, product.ListPrice)], cancellationToken);
        return Result.Success(product with { Price = prices[product.Id] });
    }

    public Task<IReadOnlyList<CatalogCategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        categories.GetAsync(
            c => new CatalogCategoryResponse(c.Id, c.Name.Value, c.Description, c.Products.Count(p => p.IsActive)),
            filter: c => c.Products.Any(p => p.IsActive),
            orderBy: q => q.OrderBy(c => c.Name.Value),
            cancellationToken: cancellationToken);

    /// <summary><c>null</c> = search by name only. Never throws for the model: it is an extra, not a new way to fail.</summary>
    private async Task<float[]?> EmbedSearchAsync(string search, CancellationToken cancellationToken)
    {
        if (!embedder.IsEnabled)
        {
            metrics.SemanticSearch(SemanticSearchOutcomes.Skipped);
            return null;
        }

        var text = search.Length > MaxEmbeddedSearchLength ? search[..MaxEmbeddedSearchLength] : search;
        using var timeout = new CancellationTokenSource(EmbeddingTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var vectors = await embedder.EmbedAsync([text], linked.Token);
            metrics.SemanticSearch(SemanticSearchOutcomes.Used);
            return vectors[0];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Without the search text: it is whatever the customer typed.
            LogSemanticSearchFailed(ex);
            metrics.SemanticSearch(SemanticSearchOutcomes.Failed);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search by meaning failed; searching by name only.")]
    private partial void LogSemanticSearchFailed(Exception exception);
}
