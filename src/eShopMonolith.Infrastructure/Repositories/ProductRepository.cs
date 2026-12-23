using System.Linq.Expressions;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Search;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>
/// The generic repository for products plus what needs EF Core: reading and setting the shadow <c>RowVersion</c> used
/// for optimistic concurrency, and the search by meaning (<c>VECTOR_DISTANCE</c>).
/// </summary>
internal sealed class ProductRepository(AppDbContext db, IOptions<SemanticSearchOptions> searchOptions)
    : Repository<Product>(db), IProductRepository
{
    public async Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var row = await Set
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                Name = p.Name.Value,
                p.Description,
                Price = p.Price.Value,
                Stock = p.Stock.Value,
                p.IsActive,
                p.CategoryId,
                CategoryName = p.Category.Name.Value,
                ImageId = p.Image != null ? p.Image.ImageId : (Guid?)null,
                RowVersion = EF.Property<byte[]>(p, ProductConfiguration.RowVersion),
                p.CreatedAtUtc,
                p.UpdatedAtUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new ProductResponse(
                row.Id, row.Name, row.Description, row.Price, row.Stock, row.IsActive, row.CategoryId, row.CategoryName, row.ImageId,
                Convert.ToBase64String(row.RowVersion), row.CreatedAtUtc, row.UpdatedAtUtc);
    }

    public bool TrySetConcurrencyToken(Product product, string concurrencyToken) =>
        TrySetRowVersion(product, ProductConfiguration.RowVersion, concurrencyToken);

    public string GetConcurrencyToken(Product product) =>
        Convert.ToBase64String(Db.Entry(product).Property<byte[]>(ProductConfiguration.RowVersion).CurrentValue);

    public async Task<Product?> GetForStockChangeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await ProductRowLocks.LockAsync(Db, [id], cancellationToken);
        return await GetByIdAsync(id, cancellationToken);
    }

    /// <summary>
    /// One query, so paging stays right: a name match or a close enough vector; name matches first, then by distance.
    /// A product without a vector yet is found by name only.
    /// </summary>
    public async Task<PagedResult<TResult>> SearchCatalogAsync<TResult>(
        CatalogProductListRequest request,
        float[] queryVector,
        Expression<Func<Product, TResult>> selector,
        CancellationToken cancellationToken = default)
    {
        var search = request.Search ?? throw new ArgumentException("A search by meaning needs a search text.", nameof(request));
        var categoryId = request.CategoryId;
        var vector = new SqlVector<float>(queryVector);
        var maxDistance = searchOptions.Value.MaxDistance;

        var query =
            from p in Set.AsNoTracking()
            where p.IsActive && (categoryId == null || p.CategoryId == categoryId)
            join e in Db.Set<ProductSearchEmbedding>() on p.Id equals e.ProductId into embeddings
            from e in embeddings.DefaultIfEmpty()
            let nameMatches = p.Name.Value.Contains(search)
            // Cosine distance is at most 2: a product without a vector sorts last among the name matches.
            let distance = e == null ? MaxCosineDistance : EF.Functions.VectorDistance("cosine", e.Vector, vector)
            where nameMatches || distance <= maxDistance
            orderby nameMatches descending, distance, p.Name.Value, p.Id
            select p;

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip(request.Skip)
            .Take(request.PageSize)
            .Select(selector)
            .ToListAsync(cancellationToken);

        return new PagedResult<TResult>(items, request.Page, request.PageSize, totalCount);
    }

    private const double MaxCosineDistance = 2.0;
}
