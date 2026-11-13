using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// Customers with their Identity account and their order and review counts – <b>one query</b> joining the shop's
/// <c>Customers</c> table with <c>AspNetUsers</c> (eShopAzure merged three modules in memory for the same page).
/// Changes (block / unblock) go through <see cref="UserManager{TUser}"/> so Identity's own rules still apply.
/// </summary>
internal sealed class CustomerDirectory(
    AppDbContext db,
    UserManager<AppUser> userManager,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : ICustomerDirectory
{
    public async Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default)
    {
        var query = Joined();
        if (request.Search is { } search)
            query = query.Where(x => x.User.Email!.Contains(search) || x.Customer.DisplayName.Value.Contains(search));

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToSummaries(query
                .OrderByDescending(x => x.User.RegisteredAtUtc)
                .ThenBy(x => x.User.Email)
                .Skip(request.Skip)
                .Take(request.PageSize))
            .ToListAsync(cancellationToken);

        return new PagedResult<CustomerSummaryResponse>(items, request.Page, request.PageSize, totalCount);
    }

    public Task<CustomerSummaryResponse?> GetAsync(string userId, CancellationToken cancellationToken = default) =>
        ToSummaries(Joined().Where(x => x.Customer.UserId == userId)).SingleOrDefaultAsync(cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => db.Customers.CountAsync(cancellationToken);

    public Task<CustomerContact?> GetContactAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        Joined()
            .Where(x => x.Customer.Id == customerId)
            .Select(x => new CustomerContact(x.User.Email!, x.Customer.DisplayName.Value))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.EmailConfirmed).SingleOrDefaultAsync(cancellationToken);

    public async Task<Result> SetBlockedAsync(string userId, bool blocked, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Only customers: the admin has no Customer row and can never be blocked from this page.
        var customerId = await db.Customers.Where(c => c.UserId == userId).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(cancellationToken);
        if (customerId is null || await userManager.FindByIdAsync(userId) is not { } user)
            return Result.Failure(CustomerErrors.NotFound);

        await userManager.SetLockoutEnabledAsync(user, true);
        // A security event for the audit trail: Identity saves the lockout, which the audit interceptor cannot see. Added
        // here, it is written by the same SaveChanges as the new lockout end (UserManager saves the whole context).
        db.Add(AuditEntry.Create(
            blocked ? AuditAction.CustomerBlocked : AuditAction.CustomerUnblocked, nameof(Customer), customerId.Value, [],
            currentUser, timeProvider.GetUtcNow().UtcDateTime));
        var result = await userManager.SetLockoutEndDateAsync(user, blocked ? DateTimeOffset.MaxValue : null);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));

        if (blocked)
        {
            // A new security stamp invalidates the customer's sign-in cookies (checked every 5 minutes at the latest, InfrastructureServiceCollectionExtensions.SecurityStampInterval).
            await userManager.UpdateSecurityStampAsync(user);
        }
        else
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        return Result.Success();
    }

    /// <summary>Customers joined with their Identity user. Filter and sort this, then project with <see cref="ToSummaries"/>.</summary>
    private IQueryable<CustomerWithUser> Joined() =>
        db.Customers
            .AsNoTracking()
            .Join(db.Users, c => c.UserId, u => u.Id, (c, u) => new CustomerWithUser { Customer = c, User = u });

    /// <summary>The last step of a query: counts through the Orders and Reviews navigations.</summary>
    private IQueryable<CustomerSummaryResponse> ToSummaries(IQueryable<CustomerWithUser> query)
    {
        var now = timeProvider.GetUtcNow();
        return query.Select(x => new CustomerSummaryResponse(
            x.Customer.UserId,
            x.User.Email!,
            x.Customer.DisplayName.Value,
            x.User.RegisteredAtUtc,
            x.User.LockoutEnd != null && x.User.LockoutEnd > now,
            x.Customer.Orders.Count,
            x.Customer.Reviews.Count,
            x.Customer.Id));
    }

    /// <summary>A class (not an anonymous type) so it can be passed between the query steps above.</summary>
    private sealed class CustomerWithUser
    {
        public required Domain.Entities.Customer Customer { get; init; }
        public required AppUser User { get; init; }
    }
}
