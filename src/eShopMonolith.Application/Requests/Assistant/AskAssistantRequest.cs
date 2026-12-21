namespace eShopMonolith.Application.Requests.Assistant;

/// <summary>A customer's new message, and the conversation before it as the browser keeps it (oldest first).</summary>
public sealed record AskAssistantRequest(string Message, IReadOnlyList<AssistantTurn> History)
{
    public const int MaxMessageLength = 500;

    /// <summary>The last turns the model sees; older ones are dropped by the browser.</summary>
    public const int MaxHistoryTurns = 10;

    /// <summary>An assistant's answer can be longer than a customer's message.</summary>
    public const int MaxHistoryTurnLength = 2_000;
}
