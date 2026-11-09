using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// Something to do after a change was saved – here: an e-mail to send ("transactional outbox"). It is saved in the
/// <b>same transaction</b> as the change it describes (e.g. the new order), so both exist or neither does.
/// A background processor works through the due messages afterwards:
/// <code>
/// saved ──send ok──► Sent (SentAtUtc set, never sent again)
///   │  ▲
///   └──┘ send failed: Attempts + 1, LastError, NextAttemptAtUtc later (back-off)
///         after MaxAttempts failures ──► Failed (FailedAtUtc set, no more attempts)
/// </code>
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

    public void MarkSent(DateTime utcNow)
    {
        SentAtUtc = utcNow;
        LastError = null;
    }

    /// <summary>
    /// Records a failed attempt and waits longer before the next one: 2, 4, 8 … seconds, at most <see cref="MaxRetryDelay"/>.
    /// After <see cref="MaxAttempts"/> failures the message is given up.
    /// </summary>
    public void MarkFailed(string error, DateTime utcNow)
    {
        Attempts++;
        LastError = error.Length > LastErrorMaxLength ? error[..LastErrorMaxLength] : error;

        if (Attempts >= MaxAttempts)
        {
            FailedAtUtc = utcNow;
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Pow(2, Attempts));
        NextAttemptAtUtc = utcNow + (delay < MaxRetryDelay ? delay : MaxRetryDelay);
    }
}
