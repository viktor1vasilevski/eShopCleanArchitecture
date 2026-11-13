namespace eShopMonolith.Application.Diagnostics;

/// <summary>Values of the <c>outcome</c> tag of <c>shop.outbox.messages</c> (<see cref="ShopMetrics"/>).</summary>
public static class OutboxOutcomes
{
    public const string Sent = "sent";
    public const string Retry = "retry";
    public const string GivenUp = "given_up";

    /// <summary>Not needed any more when its turn came (e.g. an account e-mail for a deleted user): marked done, not sent.</summary>
    public const string Skipped = "skipped";
}
