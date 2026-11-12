using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

internal sealed class CustomerAdminService(
    ICustomerDirectory directory,
    IRepository<Order> orders,
    IRepository<Review> reviews) : ICustomerAdminService
{
    public Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default) =>
        directory.GetPagedAsync(request, cancellationToken);

    public async Task<Result<CustomerDetailsResponse>> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        var customer = await directory.GetAsync(userId, cancellationToken);
        if (customer is null)
            return Result.Failure<CustomerDetailsResponse>(CustomerErrors.NotFound);

        // The newest few only: an admin page must not load an unbounded list. The totals are in the summary.
        var latest = new PagedRequest { PageSize = CustomerDetailsResponse.LatestCount };
        var customerOrders = await orders.GetPagedAsync(
            latest,
            OrderProjections.Summary,
            filter: o => o.Customer != null && o.Customer.UserId == userId,
            orderBy: OrderProjections.NewestFirst,
            cancellationToken: cancellationToken);

        var customerReviews = await reviews.GetPagedAsync(
            latest,
            r => new Responses.Review.MyReviewResponse(
                r.Id, r.ProductId, r.Product.Name.Value, r.Rating.Value, r.Title, r.Text, r.Status, r.RejectionReason,
                r.CreatedAtUtc, r.UpdatedAtUtc),
            filter: r => r.Customer.UserId == userId,
            orderBy: q => q.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            cancellationToken: cancellationToken);

        return Result.Success(new CustomerDetailsResponse(customer, customerOrders.Items, customerReviews.Items));
    }

    public Task<Result> BlockAsync(string userId, CancellationToken cancellationToken = default) =>
        directory.SetBlockedAsync(userId, blocked: true, cancellationToken);

    public Task<Result> UnblockAsync(string userId, CancellationToken cancellationToken = default) =>
        directory.SetBlockedAsync(userId, blocked: false, cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => directory.CountAsync(cancellationToken);
}
