using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeOutboxRepository : FakeRepository<OutboxMessage>, IOutboxRepository
{
    public Task<IReadOnlyList<OutboxMessage>> GetDueAsync(DateTime utcNow, int maxCount, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OutboxMessage>>(Items
            .Where(m => m.SentAtUtc == null && m.FailedAtUtc == null && m.NextAttemptAtUtc <= utcNow)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(maxCount)
            .ToList());
}

/// <summary>Only <see cref="GetContactAsync"/> is needed by the services under test.</summary>
internal sealed class FakeCustomerDirectory : ICustomerDirectory
{
    public Dictionary<Guid, CustomerContact> Contacts { get; } = [];

    public Task<CustomerContact?> GetContactAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contacts.GetValueOrDefault(customerId));

    public Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<CustomerSummaryResponse?> GetAsync(string userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<Result> SetBlockedAsync(string userId, bool blocked, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>Keeps the e-mails it was asked to send; fails for subjects listed in <see cref="FailFor"/>.</summary>
internal sealed class FakeEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public HashSet<string> FailFor { get; } = [];

    public Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        if (FailFor.Any(email.Subject.Contains))
            throw new InvalidOperationException("The e-mail service is down.");

        Sent.Add(email);
        return Task.CompletedTask;
    }
}
