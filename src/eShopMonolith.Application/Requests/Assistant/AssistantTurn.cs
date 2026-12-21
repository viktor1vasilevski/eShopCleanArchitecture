namespace eShopMonolith.Application.Requests.Assistant;

public enum AssistantSpeaker
{
    Customer = 1,
    Assistant = 2,
}

/// <summary>One message of a conversation with the shopping assistant, as the customer's browser keeps it.</summary>
public sealed record AssistantTurn(AssistantSpeaker Speaker, string Text);
