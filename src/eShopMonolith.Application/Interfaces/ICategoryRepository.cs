using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The generic repository for categories plus their row version (optimistic concurrency, Phase 20) – the same as
/// <see cref="IProductRepository"/>: the admin in the browser and Claude through MCP cannot overwrite each other's change
/// without noticing.
/// </summary>
public interface ICategoryRepository : IRepository<Category>
{
    /// <summary>The category for the edit page or the MCP tool, including its concurrency token. <c>null</c> if not found.</summary>
    Task<CategoryResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the persistence layer which version of <paramref name="category"/> the user was editing, so saving fails if
    /// someone else saved it in the meantime. Returns <c>false</c> if <paramref name="concurrencyToken"/> is not a valid token.
    /// </summary>
    bool TrySetConcurrencyToken(Category category, string concurrencyToken);
}
