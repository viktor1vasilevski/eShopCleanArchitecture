using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The first <b>specific</b> repository: everything of <see cref="IRepository{T}"/> plus what needs EF Core directly –
/// the product's row version (optimistic concurrency), which is a shadow property the domain does not know.
/// </summary>
public interface IProductRepository : IRepository<Product>
{
    /// <summary>The product for the admin's edit page, including its concurrency token. <c>null</c> if not found.</summary>
    Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the persistence layer which version of <paramref name="product"/> the user was editing,
    /// so saving fails if someone else saved it in the meantime.
    /// Returns <c>false</c> if <paramref name="concurrencyToken"/> is not a valid token.
    /// </summary>
    bool TrySetConcurrencyToken(Product product, string concurrencyToken);
}
