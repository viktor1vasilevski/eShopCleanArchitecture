using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class AssistantUsageTests
{
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");
    private static readonly DateOnly Today = new(2026, 12, 22);

    [Fact]
    public void A_new_day_starts_at_zero()
    {
        var usage = AssistantUsage.Start(Ana, Today);

        Assert.Equal(0, usage.MessageCount);
        Assert.Equal(Today, usage.Day);
        Assert.Equal(Ana.Id, usage.CustomerId);
        Assert.Equal(3, usage.RemainingOf(3));
    }

    [Fact]
    public void Messages_are_counted_up_to_the_limit_and_not_past_it()
    {
        var usage = AssistantUsage.Start(Ana, Today);

        usage.Count(2);
        usage.Count(2);
        var exception = Assert.Throws<DomainException>(() => usage.Count(2));

        Assert.Equal(DomainErrorCodes.AssistantDailyLimitReached, exception.Code);
        Assert.Equal(2, usage.MessageCount);
        Assert.True(usage.HasReached(2));
        Assert.Equal(0, usage.RemainingOf(2));
    }

    [Fact]
    public void A_lower_limit_than_the_count_leaves_nothing_remaining()
    {
        var usage = AssistantUsage.Start(Ana, Today);
        usage.Count(5);
        usage.Count(5);

        Assert.Equal(0, usage.RemainingOf(1));
    }

    [Fact]
    public void A_message_given_back_can_be_sent_again()
    {
        var usage = AssistantUsage.Start(Ana, Today);
        usage.Count(1);

        usage.GiveBack();

        Assert.Equal(0, usage.MessageCount);
        Assert.False(usage.HasReached(1));
    }

    [Fact]
    public void Nothing_is_given_back_before_a_message_is_counted()
    {
        var usage = AssistantUsage.Start(Ana, Today);

        var exception = Assert.Throws<DomainException>(usage.GiveBack);

        Assert.Equal(DomainErrorCodes.AssistantNothingToGiveBack, exception.Code);
        Assert.Equal(0, usage.MessageCount);
    }

    [Fact]
    public void A_customer_is_required()
    {
        var exception = Assert.Throws<DomainException>(() => AssistantUsage.Start(null!, Today));

        Assert.Equal(DomainErrorCodes.AssistantUsageCustomerRequired, exception.Code);
    }
}
