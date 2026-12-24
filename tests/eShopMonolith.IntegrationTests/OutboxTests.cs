using System.Data;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>The outbox against real SQL Server: the claim (UPDLOCK, READPAST) and the retention delete.</summary>
[Collection(WebAppCollection.Name)]
public sealed class OutboxTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task Processors_running_at_the_same_time_send_every_message_exactly_once()
    {
        // Four processors in parallel (plus the app's own background service) – like several app instances.
        // Without the claim each of them would read the same due rows and send the same e-mails.
        var customerId = await NewCustomerIdAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        var subjects = Enumerable.Range(0, 40).Select(i => $"We received your order race-{marker}-{i:D2}").ToList();
        var ids = await AddMessagesAsync(customerId, Enumerable.Range(0, 40).Select(i => (Sent: (DateTime?)null, Number: $"race-{marker}-{i:D2}")));

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(DrainAsync)));

        // A drainer stops when its claim finds nothing – also when the background service still holds a batch it has
        // claimed but not saved yet (READPAST and the lease hide those rows). So wait until every message is saved as
        // sent: then every sender has sent what it claimed, and a double send would already be in the list.
        await WaitUntilAsync(async () => await CountAsync(ids, m => m.SentAtUtc != null) == 40);
        var sent = factory.Emails.Sent.Where(e => e.Subject.Contains($"race-{marker}-", StringComparison.Ordinal)).ToList();
        Assert.Equal(subjects.Order(), sent.Select(e => e.Subject).Order());
    }

    /// <summary>
    /// Regression: a pooled connection keeps the isolation level of its last transaction, and READPAST is refused under
    /// Serializable (account deletion). The open connection stands for the one the pool would hand out.
    /// </summary>
    [Fact]
    public async Task A_claim_works_on_a_connection_that_was_last_used_by_a_serializable_transaction()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.OpenConnectionAsync();
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable))
            await transaction.CommitAsync();

        // Long ago, so it takes no message away from the other tests.
        var claimed = await scope.ServiceProvider.GetRequiredService<IOutboxRepository>()
            .ClaimDueAsync(new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc), 1, TimeSpan.FromMinutes(1));

        Assert.Empty(claimed);
    }

    [Fact]
    public async Task Retention_deletes_only_old_finished_messages()
    {
        var customerId = await NewCustomerIdAsync();
        var now = DateTime.UtcNow;
        var ids = await AddMessagesAsync(customerId,
        [
            (now.AddDays(-31), "old-sent"),
            (now.AddDays(-1), "recent-sent"),
        ]);
        var oldFailed = await AddGivenUpAsync(customerId, now.AddDays(-91));
        var recentFailed = await AddGivenUpAsync(customerId, now.AddDays(-10));

        await factory.WithServiceAsync<IOutboxProcessor, int>(p => p.DeleteFinishedAsync(TimeSpan.FromDays(30), TimeSpan.FromDays(90)));

        var left = await IdsThatExistAsync([.. ids, oldFailed, recentFailed]);
        Assert.Equal([ids[1], recentFailed], left);
    }

    private async Task DrainAsync()
    {
        // Each round in its own scope (own DbContext), like a separate processor.
        while ((await factory.WithServiceAsync<IOutboxProcessor, OutboxRound>(p => p.ProcessDueAsync())).Handled > 0)
        {
        }
    }

    /// <summary>Polls with a timeout – never a fixed sleep.</summary>
    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Not every outbox message was saved as sent in time.");
            await Task.Delay(100);
        }
    }

    private async Task<Guid> NewCustomerIdAsync()
    {
        var customer = await factory.RegisterCustomerAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<Customer>()
            .Where(c => db.Users.Any(u => u.Id == c.UserId && u.Email == customer.Email))
            .Select(c => c.Id)
            .SingleAsync();
    }

    private async Task<List<Guid>> AddMessagesAsync(Guid customerId, IEnumerable<(DateTime? Sent, string Number)> messages)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var ids = new List<Guid>();
        foreach (var (sentAt, number) in messages)
        {
            var message = NewMessage(customerId, number);
            if (sentAt is { } at)
                message.MarkSent(at);
            outbox.Add(message);
            ids.Add(message.Id);
        }

        Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess);
        return ids;
    }

    private async Task<Guid> AddGivenUpAsync(Guid customerId, DateTime failedAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var message = NewMessage(customerId, "given-up");
        for (var i = 0; i < OutboxMessage.MaxAttempts; i++)
            message.MarkFailed("down", failedAt);
        scope.ServiceProvider.GetRequiredService<IOutboxRepository>().Add(message);
        Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess);
        return message.Id;
    }

    private static OutboxMessage NewMessage(Guid customerId, string number)
    {
        var payload = new OrderEventMessage(
            OrderEventType.Placed, Guid.NewGuid(), number, "outbox@test.local", "Outbox Test", 1m, DateTime.UtcNow).Serialize();
        return OutboxMessage.Create(OrderEventMessage.MessageType, payload, customerId, DateTime.UtcNow);
    }

    private async Task<int> CountAsync(List<Guid> ids, System.Linq.Expressions.Expression<Func<OutboxMessage, bool>> predicate)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<OutboxMessage>().Where(m => ids.Contains(m.Id)).CountAsync(predicate);
    }

    private async Task<List<Guid>> IdsThatExistAsync(List<Guid> ids)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var existing = await db.Set<OutboxMessage>().Where(m => ids.Contains(m.Id)).Select(m => m.Id).ToListAsync();
        return [.. ids.Where(existing.Contains)];
    }
}
