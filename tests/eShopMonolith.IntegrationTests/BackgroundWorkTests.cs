using System.Diagnostics.Metrics;
using System.Net;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The background work never wakes the database just to look. It uses it for a signal (a new outbox message),
/// a known retry, or a sweep while somebody else has just used the database anyway.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class BackgroundWorkTests(EShopWebApplicationFactory factory)
{
    private static readonly TimeSpan SeveralSweeps = EShopWebApplicationFactory.BackgroundSweepInterval * 3;

    [Fact]
    public async Task An_idle_app_opens_no_database_connection_by_itself()
    {
        await WaitUntilTheDatabaseIsIdleAsync(factory.Services);
        using var connections = ConnectionsOf(factory.Services);

        // Watching for something that must NOT happen needs a time window: several sweep intervals with nothing to do.
        await Task.Delay(SeveralSweeps);

        Assert.DoesNotContain(connections.GetMeasurementSnapshot(), m => Equals(m.Tags["source"], DatabaseActivity.Background));
    }

    [Fact]
    public async Task A_new_outbox_message_is_sent_at_once_without_any_sweep()
    {
        // The checkout's commit signals the background work; nothing waits for a poll interval.
        var customer = await factory.RegisterCustomerAsync();
        await WaitUntilTheDatabaseIsIdleAsync(factory.Services);

        var number = await PlaceOrderAsync(customer);

        var email = await factory.Emails.WaitForAsync($"We received your order {number}", TimeSpan.FromSeconds(5));
        Assert.Equal(customer.Email, email.To);
    }

    [Fact]
    public async Task A_message_nobody_announced_waits_until_the_database_is_used_and_is_then_sent()
    {
        // E.g. written by another instance, or left over from before a restart: no signal reaches this process.
        var customerId = await NewCustomerIdAsync();
        var number = $"unannounced-{Guid.NewGuid():N}"[..24];
        await WaitUntilTheDatabaseIsIdleAsync(factory.Services);
        await InsertPastEfCoreAsync(customerId, number);

        // The database is idle: no sweep, so the message waits (it costs nothing to wait).
        await Task.Delay(SeveralSweeps);
        Assert.DoesNotContain(factory.Emails.Sent, e => e.Subject.Contains(number, StringComparison.Ordinal));

        // A request uses the database (the smoke test's probe does exactly this): the next sweep sends the message.
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        await factory.Emails.WaitForAsync($"We received your order {number}", TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_failed_send_is_tried_again_when_its_back_off_ends()
    {
        var customer = await factory.RegisterCustomerAsync();
        factory.Emails.FailOnce(e => e.To == customer.Email && e.Subject.StartsWith("We received your order", StringComparison.Ordinal));

        var number = await PlaceOrderAsync(customer);

        // The first attempt failed; the retry (2 s back-off) comes from the time the processor reported, not from a poll.
        await factory.Emails.WaitForAsync($"We received your order {number}", TimeSpan.FromSeconds(10));

        // The processor sends first and saves "sent" afterwards (at-least-once), so the e-mail can arrive a moment
        // before the row says so. Reading at once failed on the build agent ("Sequence contains no elements").
        int? attempts = null;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (attempts is null && DateTime.UtcNow < deadline)
        {
            attempts = await factory.WithServiceAsync<AppDbContext, int?>(db => db.Set<OutboxMessage>()
                .Where(m => m.Type == OrderEventMessage.MessageType && m.Payload.Contains(number) && m.SentAtUtc != null)
                .Select(m => (int?)m.Attempts)
                .SingleOrDefaultAsync());
            if (attempts is null)
                await Task.Delay(50);
        }

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task In_production_start_up_does_not_touch_the_database_and_seeding_waits_for_the_first_use()
    {
        await using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        var seededBefore = CountSeedingLogs();
        using var client = production.CreateClient();

        // Started, and answering – without a single connection.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        await Task.Delay(SeveralSweeps);
        var activity = production.Services.GetRequiredService<DatabaseActivity>();
        Assert.Null(activity.LastUsedUtc);
        Assert.Equal(seededBefore, CountSeedingLogs());

        // The first use (here the readiness probe, as after a deployment) lets the first sweep run the seeding.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        await WaitUntilAsync(() => CountSeedingLogs() > seededBefore, "the identity seeding did not run");
    }

    /// <summary>
    /// App Service asks a container that has just started for "/", over plain HTTP and past its own front end
    /// (docs/architecture.md). A visitor always comes over HTTPS.
    /// </summary>
    [Fact]
    public async Task The_platforms_request_at_a_cold_start_does_not_touch_the_database()
    {
        await using var production = factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("https_port", "443")); // ASPNETCORE_HTTPS_PORT in infra/main.bicep
        using var platform = production.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });
        using var visitor = production.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        var activity = production.Services.GetRequiredService<DatabaseActivity>();

        var answer = await platform.GetAsync("/");

        Assert.Equal(HttpStatusCode.TemporaryRedirect, answer.StatusCode);
        Assert.Equal("https://localhost/", answer.Headers.Location?.ToString());
        Assert.Null(activity.LastUsedUtc);

        // The same page for a visitor does use it: the check above looks at the right thing.
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/")).StatusCode);
        Assert.NotNull(activity.LastUsedUtc);
    }

    /// <summary>"An admin user already exists" – logged by the seeder; the test database has its admin already.</summary>
    private int CountSeedingLogs() =>
        factory.Logs.Entries.Count(e => e.Message.StartsWith("An admin user already exists", StringComparison.Ordinal));

    private static MetricCollector<long> ConnectionsOf(IServiceProvider services) =>
        new(services.GetRequiredService<IMeterFactory>(), ShopTelemetry.Name, DatabaseActivity.ConnectionsInstrument);

    /// <summary>Waits until nobody has used the database for longer than the activity window: no sweep may run now.</summary>
    private static Task WaitUntilTheDatabaseIsIdleAsync(IServiceProvider services)
    {
        var activity = services.GetRequiredService<DatabaseActivity>();
        var quietFor = EShopWebApplicationFactory.BackgroundActivityWindow + EShopWebApplicationFactory.BackgroundCheckInterval * 3;
        return WaitUntilAsync(
            () => activity.LastUsedUtc is not { } last || DateTime.UtcNow - last > quietFor,
            "the database did not become idle");
    }

    /// <summary>Polls with a timeout – never a fixed sleep for something that should happen.</summary>
    private static async Task WaitUntilAsync(Func<bool> condition, string failure)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Timed out: {failure}.");
            await Task.Delay(50);
        }
    }

    private async Task<string> PlaceOrderAsync(TestCustomer customer)
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        await customer.AddToBasketAsync(productId);
        var checkout = await customer.CheckoutAsync();
        Assert.Equal(HttpStatusCode.Redirect, checkout.StatusCode);
        var orderId = Guid.Parse(checkout.Headers.Location!.OriginalString["/Orders/Details/".Length..]);
        return await factory.WithServiceAsync<AppDbContext, string>(db =>
            db.Set<Order>().Where(o => o.Id == orderId).Select(o => o.Number).SingleAsync());
    }

    private async Task<Guid> NewCustomerIdAsync()
    {
        var customer = await factory.RegisterCustomerAsync();
        return await factory.WithServiceAsync<AppDbContext, Guid>(db => db.Set<Customer>()
            .Where(c => db.Users.Any(u => u.Id == c.UserId && u.Email == customer.Email))
            .Select(c => c.Id)
            .SingleAsync());
    }

    /// <summary>A plain ADO.NET insert: no EF Core, so neither the outbox signal nor the activity tracking sees it.</summary>
    private async Task InsertPastEfCoreAsync(Guid customerId, string number)
    {
        var now = DateTime.UtcNow;
        var payload = new OrderEventMessage(
            OrderEventType.Placed, Guid.NewGuid(), number, "unannounced@test.local", "Unannounced", 1m, now).Serialize();

        await using var connection = new SqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO [OutboxMessages] ([Id], [Type], [Payload], [CustomerId], [OccurredAtUtc], [NextAttemptAtUtc], [Attempts], [CreatedAtUtc])
            VALUES (@id, @type, @payload, @customerId, @now, @now, 0, @now)
            """;
        command.Parameters.AddWithValue("@id", Guid.NewGuid());
        command.Parameters.AddWithValue("@type", OrderEventMessage.MessageType);
        command.Parameters.AddWithValue("@payload", payload);
        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.Add(new SqlParameter("@now", System.Data.SqlDbType.DateTime2) { Value = now });
        await command.ExecuteNonQueryAsync();
    }
}
