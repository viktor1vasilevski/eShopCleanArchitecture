using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>
/// The generic repository for products plus the two things that need EF Core: reading and setting the
/// shadow <c>RowVersion</c> used for optimistic concurrency.
/// </summary>
internal sealed class ProductRepository(AppDbContext db) : Repository<Product>(db), IProductRepository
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

    public bool TrySetConcurrencyToken(Product product, string concurrencyToken)
    {
        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(concurrencyToken);
        }
        catch (FormatException)
        {
            return false;
        }

        // EF Core adds "WHERE RowVersion = <original value>" to the UPDATE. Setting the original value to the
        // version the user loaded makes the save fail if the row was changed after the edit form was opened.
        Db.Entry(product).Property<byte[]>(ProductConfiguration.RowVersion).OriginalValue = rowVersion;
        return true;
    }
}
