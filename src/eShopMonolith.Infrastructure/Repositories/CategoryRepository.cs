using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>The generic repository for categories plus the shadow <c>RowVersion</c> for the edit form and MCP (Phase 20).</summary>
internal sealed class CategoryRepository(AppDbContext db) : Repository<Category>(db), ICategoryRepository
{
    public async Task<CategoryResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var row = await Set
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                c.Id,
                Name = c.Name.Value,
                c.Description,
                ProductCount = c.Products.Count,
                RowVersion = EF.Property<byte[]>(c, CategoryConfiguration.RowVersion),
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new CategoryResponse(
                row.Id, row.Name, row.Description, row.ProductCount, Convert.ToBase64String(row.RowVersion),
                row.CreatedAtUtc, row.UpdatedAtUtc);
    }

    public bool TrySetConcurrencyToken(Category category, string concurrencyToken) =>
        TrySetRowVersion(category, CategoryConfiguration.RowVersion, concurrencyToken);
}
