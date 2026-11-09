using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>The generic repository for reviews plus the shadow <c>RowVersion</c> for moderation.</summary>
internal sealed class ReviewRepository(AppDbContext db) : Repository<Review>(db), IReviewRepository
{
    public async Task<PagedResult<ReviewModerationItemResponse>> GetModerationPagedAsync(
        ReviewModerationListRequest request, CancellationToken cancellationToken = default)
    {
        var query = Set.AsNoTracking();

        if (request.Status is { } status)
            query = query.Where(r => r.Status == status);
        if (request.Search is { } search)
            query = query.Where(r =>
                r.Customer.DisplayName.Value.Contains(search) || r.Title!.Contains(search) || r.Text.Contains(search));

        var totalCount = await query.CountAsync(cancellationToken);

        // Oldest first: the review that has waited longest is handled first.
        var rows = await query
            .OrderBy(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Skip(request.Skip)
            .Take(request.PageSize)
            .Select(r => new
            {
                r.Id,
                r.ProductId,
                ProductName = r.Product.Name.Value,
                AuthorName = r.Customer.DisplayName.Value,
                Rating = r.Rating.Value,
                r.Title,
                r.Text,
                r.Status,
                r.RejectionReason,
                r.CreatedAtUtc,
                r.UpdatedAtUtc,
                RowVersion = EF.Property<byte[]>(r, ReviewConfiguration.RowVersion),
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(r => new ReviewModerationItemResponse(
                r.Id, r.ProductId, r.ProductName, r.AuthorName, r.Rating, r.Title, r.Text, r.Status,
                r.RejectionReason, r.CreatedAtUtc, r.UpdatedAtUtc, Convert.ToBase64String(r.RowVersion)))
            .ToList();

        return new PagedResult<ReviewModerationItemResponse>(items, request.Page, request.PageSize, totalCount);
    }

    public bool TrySetConcurrencyToken(Review review, string concurrencyToken)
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

        Db.Entry(review).Property<byte[]>(ReviewConfiguration.RowVersion).OriginalValue = rowVersion;
        return true;
    }
}
