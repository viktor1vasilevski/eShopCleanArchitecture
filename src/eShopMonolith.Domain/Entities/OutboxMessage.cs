using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// Something to do after a change was saved – here: an e-mail to send ("transactional outbox"). It is saved in the
/// <b>same transaction</b> as the change it describes (e.g. the new order), so both exist or neither does.
/// A background processor works through the due messages afterwards:
/// <code>
/// saved ──Claim──► claimed (LockedUntilUtc = now + lease) ──send ok──► Sent (SentAtUtc set, never sent again)
///   ▲                 │
///   │                 ├─ send failed: Attempts + 1, LastError, NextAttemptAtUtc later (back-off), lock released
///   │                 │    after MaxAttempts failures ──► Failed (FailedAtUtc set, no more attempts)
///   └─────────────────┘ the processor died: the lease runs out and the message is due again
/// </code>
/// The claim is what keeps two app instances from sending the same e-mail: only one of them can hold the lease.
/// </summary>
public sealed class OutboxMessage : Entity
{
    public const int TypeMaxLength = 100;
    public const int LastErrorMaxLength = 1000;
    public const int MaxAttempts = 10;

    /// <summary>Longest wait between two attempts, so a long outage does not delay the message for hours afterwards.</summary>
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(5);

    /// <summary>What kind of message, e.g. "OrderEvent". Lets the processor handle it.</summary>
    public string Type { get; private set; } = null!;

    /// <summary>The serialized message. Contains personal data (e-mail address): never log it.</summary>
    public string Payload { get; private set; } = null!;

    /// <summary>
    /// The customer the message is about. A foreign key with cascade: deleting the account deletes their messages
    /// (they contain the address).
    /// </summary>
    public Guid CustomerId { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }

    /// <summary>Set after <see cref="MaxAttempts"/> failed attempts; the message is kept for inspection but not retried.</summary>
    public DateTime? FailedAtUtc { get; private set; }

    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>
    /// Until when a processor holds this message (it is sending it). <c>null</c> = nobody. A lease, not a lock that has
    /// to be released: if the processor dies, the message is simply due again once the time has passed.
    /// </summary>
    public DateTime? LockedUntilUtc { get; private set; }

    public bool IsSent => SentAtUtc is not null;

    // For EF Core only.
    private OutboxMessage() { }

    public static OutboxMessage Create(string type, string payload, Guid customerId, DateTime occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(type.Length, TypeMaxLength);
        ArgumentOutOfRangeException.ThrowIfEqual(customerId, Guid.Empty);

        return new OutboxMessage
        {
            Type = type,
            Payload = payload,
            CustomerId = customerId,
            OccurredAtUtc = occurredAtUtc,
            NextAttemptAtUtc = occurredAtUtc,
        };
    }

    /// <summary>
    /// Whether a processor may take the message now: not sent, not given up, its next attempt is due and nobody holds it.
    /// The database asks the same question in one statement when it claims messages (<c>OutboxRepository</c>).
    /// </summary>
    public bool IsDueAt(DateTime utcNow) =>
        SentAtUtc is null && FailedAtUtc is null && NextAttemptAtUtc <= utcNow
        && (LockedUntilUtc is null || LockedUntilUtc < utcNow);

    /// <summary>Takes the message for <paramref name="lease"/>, so no other processor sends it meanwhile.</summary>
    public void Claim(DateTime utcNow, TimeSpan lease)
    {
        if (!IsDueAt(utcNow))
            throw new InvalidOperationException("Only a due message that nobody holds can be claimed.");
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lease, TimeSpan.Zero);

        LockedUntilUtc = utcNow + lease;
    }

    public void MarkSent(DateTime utcNow)
    {
        SentAtUtc = utcNow;
        LastError = null;
        LockedUntilUtc = null;
    }

    /// <summary>
    /// Records a failed attempt and waits longer before the next one: 2, 4, 8 … seconds, at most <see cref="MaxRetryDelay"/>.
    /// After <see cref="MaxAttempts"/> failures the message is given up.
    /// </summary>
    public void MarkFailed(string error, DateTime utcNow)
    {
        Attempts++;
        LastError = error.Length > LastErrorMaxLength ? error[..LastErrorMaxLength] : error;
        // Released at once: the back-off below decides when it is tried again, not the lease.
        LockedUntilUtc = null;

        if (Attempts >= MaxAttempts)
        {
            FailedAtUtc = utcNow;
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Pow(2, Attempts));
        NextAttemptAtUtc = utcNow + (delay < MaxRetryDelay ? delay : MaxRetryDelay);
    }
}
