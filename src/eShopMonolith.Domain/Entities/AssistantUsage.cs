using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// How many messages a customer sent the shopping assistant on one UTC day: the daily limit's counter. Kept in the
/// database because the app restarts often (F1), and a counter in memory would start again at zero.
/// </summary>
public sealed class AssistantUsage : Entity
{
    public Guid CustomerId { get; private set; }
    public Customer Customer { get; private set; } = null!;

    public DateOnly Day { get; private set; }

    public int MessageCount { get; private set; }

    // For EF Core only.
    private AssistantUsage() { }

    public static AssistantUsage Start(Customer customer, DateOnly day)
    {
        if (customer is null)
            throw new DomainException(DomainErrorCodes.AssistantUsageCustomerRequired, "Customer is required.");

        return new AssistantUsage { Customer = customer, CustomerId = customer.Id, Day = day };
    }

    public bool HasReached(int dailyLimit) => MessageCount >= dailyLimit;

    public int RemainingOf(int dailyLimit) => Math.Max(0, dailyLimit - MessageCount);

    /// <summary>One message, before the model is asked: counted afterwards, messages sent at once would pass the limit.</summary>
    public void Count(int dailyLimit)
    {
        if (HasReached(dailyLimit))
            throw new DomainException(DomainErrorCodes.AssistantDailyLimitReached, "The assistant's daily limit is reached.");

        MessageCount++;
    }

    /// <summary>A counted message the assistant could not answer.</summary>
    public void GiveBack()
    {
        if (MessageCount == 0)
            throw new DomainException(DomainErrorCodes.AssistantNothingToGiveBack, "No message is counted.");

        MessageCount--;
    }
}
