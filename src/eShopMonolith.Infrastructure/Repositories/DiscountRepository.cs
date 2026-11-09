using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>The generic repository for discounts plus the shadow <c>RowVersion</c> for the edit form.</summary>
internal sealed class DiscountRepository(AppDbContext db) : Repository<Discount>(db), IDiscountRepository
{
    public async Task<DiscountResponse?> GetForEditAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var row = await Set
            .AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new
            {
                Discount = d,
                TargetName = d.Product != null ? d.Product.Name.Value : d.Category != null ? d.Category.Name.Value : string.Empty,
                RowVersion = EF.Property<byte[]>(d, DiscountConfiguration.RowVersion),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
            return null;

        var d = row.Discount;
        return new DiscountResponse(
            d.Id, d.Name.Value, d.Type, d.Value, d.Scope, d.ProductId ?? d.CategoryId ?? Guid.Empty, row.TargetName,
            d.StartsAtUtc, d.EndsAtUtc, d.IsEnabled, d.GetStatus(utcNow), Convert.ToBase64String(row.RowVersion),
            d.CreatedAtUtc, d.UpdatedAtUtc);
    }

    public bool TrySetConcurrencyToken(Discount discount, string concurrencyToken)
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

        Db.Entry(discount).Property<byte[]>(DiscountConfiguration.RowVersion).OriginalValue = rowVersion;
        return true;
    }
}
