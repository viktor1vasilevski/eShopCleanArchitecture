using System.Diagnostics;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class OutboxProcessorTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly FakeAccountEmailContent _accountContent = new();

    private readonly TestMeterFactory _meters = new();

    public void Dispose() => _meters.Dispose();

    private OutboxProcessor CreateProcessor(TimeSpan? sendTimeout = null) =>
        new(_outbox, _sender, new AccountEmailComposer(_accountContent, new FakeAccountLinks()), _unitOfWork, _clock, _meters.Metrics,
            NullLogger<OutboxProcessor>.Instance)
        {
            SendTimeout = sendTimeout ?? OutboxProcessor.DefaultSendTimeout,
        };

    [Fact]
    public async Task Each_message_is_counted_by_outcome_and_gets_its_own_span()
    {
        using var handled = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.outbox.messages");
        using var spans = new ActivityCollector(ShopTelemetry.Name);
        Add(OrderEventType.Placed, "2026-001010");
        Add(OrderEventType.Shipped, "2026-001011");
        _sender.FailFor.Add("2026-001011");

        await CreateProcessor().ProcessDueAsync();

        var outcomes = handled.GetMeasurementSnapshot().Select(m => m.Tags["outcome"]).Order().ToList();
        Assert.Equal(["retry", "sent"], outcomes);

        var batch = Assert.Single(spans.Stopped, a => a.OperationName == "Outbox.ProcessDue");
        var sends = spans.Stopped.Where(a => a.OperationName == "Outbox.Send").ToList();
        Assert.Equal(2, sends.Count);
        Assert.All(sends, s => Assert.Equal(batch.SpanId, s.ParentSpanId));
        Assert.Single(sends, s => s.Status == ActivityStatusCode.Error);
    }

    [Fact]
    public async Task An_empty_round_creates_no_span()
    {
        // The poll runs every few seconds; an empty round must not fill the traces.
        using var spans = new ActivityCollector(ShopTelemetry.Name);

        await CreateProcessor().ProcessDueAsync();

        Assert.Empty(spans.Stopped);
    }

    private OutboxMessage Add(OrderEventType type, string number)
    {
        var payload = new OrderEventMessage(type, Guid.NewGuid(), number, "ana@test.local", "Ana", 42.5m, Now.UtcDateTime).Serialize();
        var message = OutboxMessage.Create(OrderEventMessage.MessageType, payload, Guid.NewGuid(), Now.UtcDateTime);
        _outbox.Items.Add(message);
        return message;
    }

    [Fact]
    public async Task Due_messages_are_sent_and_marked()
    {
        var message = Add(OrderEventType.Placed, "2026-001000");

        var handled = await CreateProcessor().ProcessDueAsync();

        Assert.Equal(1, handled);
        var email = Assert.Single(_sender.Sent);
        Assert.Equal("ana@test.local", email.To);
        Assert.Equal("We received your order 2026-001000", email.Subject);
        Assert.Contains("42.50", email.Body);
        Assert.True(message.IsSent);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_failure_waits_and_does_not_block_the_others()
    {
        var failing = Add(OrderEventType.Shipped, "2026-001001");
        var fine = Add(OrderEventType.Cancelled, "2026-001002");
        _sender.FailFor.Add("2026-001001");

        await CreateProcessor().ProcessDueAsync();

        Assert.True(fine.IsSent);
        Assert.False(failing.IsSent);
        Assert.Equal(1, failing.Attempts);
        Assert.True(failing.NextAttemptAtUtc > Now.UtcDateTime);

        // Not due yet: the next round right away does not try again.
        Assert.Equal(0, await CreateProcessor().ProcessDueAsync());
    }

    [Fact]
    public async Task A_message_is_given_up_after_the_last_attempt()
    {
        var message = Add(OrderEventType.Placed, "2026-001003");
        _sender.FailFor.Add("2026-001003");

        for (var i = 0; i < OutboxMessage.MaxAttempts; i++)
        {
            _clock.Now = _clock.Now.AddHours(1); // always due
            await CreateProcessor().ProcessDueAsync();
        }

        Assert.NotNull(message.FailedAtUtc);
        Assert.Equal(OutboxMessage.MaxAttempts, message.Attempts);
        _clock.Now = _clock.Now.AddHours(1);
        Assert.Equal(0, await CreateProcessor().ProcessDueAsync());
    }

    [Fact]
    public async Task Each_message_is_saved_as_soon_as_it_is_handled()
    {
        // A crash in the middle of a round then repeats at most one e-mail, not the whole round.
        Add(OrderEventType.Placed, "2026-001020");
        Add(OrderEventType.Placed, "2026-001021");
        Add(OrderEventType.Placed, "2026-001022");

        await CreateProcessor().ProcessDueAsync();

        Assert.Equal(3, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_message_claimed_by_another_processor_is_skipped()
    {
        var taken = Add(OrderEventType.Placed, "2026-001030");
        taken.Claim(Now.UtcDateTime, OutboxProcessor.Lease); // e.g. the other app instance is sending it

        Assert.Equal(0, await CreateProcessor().ProcessDueAsync());
        Assert.Empty(_sender.Sent);

        // That instance died: after the lease the message goes out.
        _clock.Now = _clock.Now + OutboxProcessor.Lease + TimeSpan.FromSeconds(1);
        Assert.Equal(1, await CreateProcessor().ProcessDueAsync());
        Assert.True(taken.IsSent);
    }

    [Fact]
    public async Task No_send_starts_when_the_lease_would_run_out_during_it()
    {
        var first = Add(OrderEventType.Placed, "2026-001050");
        var second = Add(OrderEventType.Placed, "2026-001051");
        // The first send is very slow: afterwards less than SendTimeout is left of the lease.
        _sender.BeforeSend = (_, _) =>
        {
            _clock.Now += OutboxProcessor.Lease - OutboxProcessor.DefaultSendTimeout + TimeSpan.FromSeconds(1);
            return Task.CompletedTask;
        };

        var handled = await CreateProcessor().ProcessDueAsync();

        // The second one is not sent: another instance may claim it once the lease is over.
        Assert.Equal(1, handled);
        Assert.True(first.IsSent);
        Assert.False(second.IsSent);
        Assert.Equal(0, second.Attempts);
        Assert.NotNull(second.LockedUntilUtc);
    }

    [Fact]
    public async Task A_send_that_hangs_is_cancelled_and_counts_as_a_failed_attempt()
    {
        var message = Add(OrderEventType.Placed, "2026-001060");
        _sender.BeforeSend = (_, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);

        var handled = await CreateProcessor(sendTimeout: TimeSpan.FromMilliseconds(100)).ProcessDueAsync();

        Assert.Equal(1, handled);
        Assert.False(message.IsSent);
        Assert.Equal(1, message.Attempts);
        Assert.StartsWith("Timeout:", message.LastError, StringComparison.Ordinal);
        Assert.Null(message.LockedUntilUtc); // released: the back-off decides when it is tried again
    }

    [Fact]
    public async Task Old_finished_messages_are_deleted_and_waiting_ones_are_kept()
    {
        var oldSent = Add(OrderEventType.Placed, "2026-001040");
        oldSent.MarkSent(Now.UtcDateTime.AddDays(-31));
        var recentSent = Add(OrderEventType.Placed, "2026-001041");
        recentSent.MarkSent(Now.UtcDateTime.AddDays(-1));
        var waiting = Add(OrderEventType.Placed, "2026-001042");

        var deleted = await CreateProcessor().DeleteFinishedAsync(TimeSpan.FromDays(30), TimeSpan.FromDays(90));

        Assert.Equal(1, deleted);
        Assert.Equal([recentSent, waiting], _outbox.Items);
        Assert.Equal((Now.UtcDateTime.AddDays(-30), Now.UtcDateTime.AddDays(-90)), _outbox.LastDelete);
    }

    [Fact]
    public void Messages_never_print_the_address()
    {
        var message = new OrderEventMessage(OrderEventType.Placed, Guid.NewGuid(), "2026-001000", "ana@test.local", "Ana", 1m, Now.UtcDateTime);
        var email = OrderEmailComposer.Compose(message);

        Assert.DoesNotContain("ana@", message.ToString());
        Assert.DoesNotContain("ana@", email.ToString());
    }
}
