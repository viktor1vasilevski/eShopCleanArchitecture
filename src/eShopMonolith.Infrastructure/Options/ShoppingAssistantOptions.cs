using eShopMonolith.Application.Settings;

namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>ShoppingAssistant</c>. With <see cref="Deployment"/> (and <c>SemanticSearch:Endpoint</c>, the same Azure
/// OpenAI account): signed-in customers get the assistant; without it the assistant is not offered.
/// </summary>
public sealed class ShoppingAssistantOptions
{
    public const string SectionName = "ShoppingAssistant";

    /// <summary>The chat model's deployment, named for its use (<c>shopping-assistant</c>), so a model change keeps it.</summary>
    public string? Deployment { get; set; }

    /// <summary>Answered messages a customer may send in one UTC day.</summary>
    public int DailyMessageLimit { get; set; } = ShoppingAssistantLimits.DefaultDailyMessageLimit;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Deployment);
}
