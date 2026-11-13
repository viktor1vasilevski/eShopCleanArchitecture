using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Only the contacts, summaries and the e-mail confirmation are needed by the services under test.</summary>
internal sealed class FakeCustomerDirectory : ICustomerDirectory
{
    public Dictionary<Guid, CustomerContact> Contacts { get; } = [];

    public Task<CustomerContact?> GetContactAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contacts.GetValueOrDefault(customerId));

    public Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Dictionary<string, CustomerSummaryResponse> Summaries { get; } = [];

    public Task<CustomerSummaryResponse?> GetAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Summaries.GetValueOrDefault(userId));

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <summary>Every user is confirmed unless listed here.</summary>
    public HashSet<string> UnconfirmedUserIds { get; } = [];

    public Task<bool> IsEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(!UnconfirmedUserIds.Contains(userId));

    public Task<Result> SetBlockedAsync(string userId, bool blocked, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
