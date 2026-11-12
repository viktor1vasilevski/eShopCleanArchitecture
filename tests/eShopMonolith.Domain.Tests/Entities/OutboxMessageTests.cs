using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class OutboxMessageTests
{
    private static readonly DateTime Now = new(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc);

    private static OutboxMessage NewMessage() => OutboxMessage.Create("OrderEvent", "{}", Guid.NewGuid(), Now);

    [Fact]
    public void A_new_message_is_due_at_once()
    {
        var message = NewMessage();

        Assert.Equal(Now, message.NextAttemptAtUtc);
        Assert.False(message.IsSent);
    }

    [Fact]
    public void Failures_wait_longer_each_time_up_to_five_minutes()
    {
        var message = NewMessage();

        message.MarkFailed("down", Now);
        Assert.Equal(Now.AddSeconds(2), message.NextAttemptAtUtc);
        message.MarkFailed("down", Now);
        Assert.Equal(Now.AddSeconds(4), message.NextAttemptAtUtc);

        // Attempt 9: 2^9 = 512 s, capped at 5 minutes.
        for (var i = 0; i < 7; i++)
            message.MarkFailed("down", Now);
        Assert.Equal(9, message.Attempts);
        Assert.Equal(Now + OutboxMessage.MaxRetryDelay, message.NextAttemptAtUtc);
        Assert.Null(message.FailedAtUtc);
    }

    [Fact]
    public void After_the_maximum_attempts_it_is_given_up()
    {
        var message = NewMessage();

        for (var i = 0; i < OutboxMessage.MaxAttempts; i++)
            message.MarkFailed("down", Now);

        Assert.Equal(Now, message.FailedAtUtc);
    }

    [Fact]
    public void Sent_clears_the_last_error()
    {
        var message = NewMessage();
        message.MarkFailed("down", Now);

        message.MarkSent(Now.AddMinutes(1));

        Assert.True(message.IsSent);
        Assert.Null(message.LastError);
    }

    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    [Fact]
    public void A_claimed_message_is_not_due_for_anyone_else_until_the_lease_runs_out()
    {
        var message = NewMessage();

        message.Claim(Now, Lease);

        Assert.Equal(Now + Lease, message.LockedUntilUtc);
        Assert.False(message.IsDueAt(Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() => message.Claim(Now.AddMinutes(1), Lease));
        // The processor that held it died: after the lease the message is due again.
        Assert.True(message.IsDueAt(Now + Lease + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Sending_or_failing_releases_the_claim()
    {
        var sent = NewMessage();
        var failed = NewMessage();
        sent.Claim(Now, Lease);
        failed.Claim(Now, Lease);

        sent.MarkSent(Now);
        failed.MarkFailed("down", Now);

        Assert.Null(sent.LockedUntilUtc);
        Assert.Null(failed.LockedUntilUtc);
        Assert.False(sent.IsDueAt(Now.AddDays(1)));
        // The back-off decides when a failed message is tried again, not the lease.
        Assert.True(failed.IsDueAt(failed.NextAttemptAtUtc));
    }

    [Fact]
    public void A_given_up_message_is_never_due_again()
    {
        var message = NewMessage();
        for (var i = 0; i < OutboxMessage.MaxAttempts; i++)
            message.MarkFailed("down", Now);

        Assert.False(message.IsDueAt(Now.AddYears(1)));
    }
}
