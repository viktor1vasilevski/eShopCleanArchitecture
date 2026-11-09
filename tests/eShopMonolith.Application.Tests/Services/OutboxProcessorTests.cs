using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class OutboxProcessorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTimeProvider _clock = new(Now);

    private OutboxProcessor CreateProcessor() =>
        new(_outbox, _sender, _unitOfWork, _clock, NullLogger<OutboxProcessor>.Instance);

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
    public void Messages_never_print_the_address()
    {
        var message = new OrderEventMessage(OrderEventType.Placed, Guid.NewGuid(), "2026-001000", "ana@test.local", "Ana", 1m, Now.UtcDateTime);
        var email = OrderEmailComposer.Compose(message);

        Assert.DoesNotContain("ana@", message.ToString());
        Assert.DoesNotContain("ana@", email.ToString());
    }
}
