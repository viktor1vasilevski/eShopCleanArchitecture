namespace eShopMonolith.Application.Settings;

/// <summary>The assistant's limits, from configuration (<c>ShoppingAssistant</c>), registered by Infrastructure.</summary>
public sealed record ShoppingAssistantLimits(int DailyMessageLimit)
{
    public const int DefaultDailyMessageLimit = 20;
}
