using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Adds the row version, as <see cref="IProductRepository"/> does.</summary>
public interface ICategoryRepository : IRepository<Category>
{
    /// <summary>Including the concurrency token.</summary>
    Task<CategoryResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The version the user was editing: saving fails if someone else saved meanwhile. <c>false</c> for an unreadable
    /// token.
    /// </summary>
    bool TrySetConcurrencyToken(Category category, string concurrencyToken);
}
