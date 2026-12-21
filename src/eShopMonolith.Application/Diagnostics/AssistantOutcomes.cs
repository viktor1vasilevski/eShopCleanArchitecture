namespace eShopMonolith.Application.Diagnostics;

/// <summary>The <c>outcome</c> tag of <c>shop.assistant.messages</c>.</summary>
public static class AssistantOutcomes
{
    public const string Answered = "answered";

    /// <summary>The provider's content filter refused the message; the shop answered itself.</summary>
    public const string Filtered = "filtered";

    /// <summary>The daily limit was reached; the model was not called.</summary>
    public const string Limited = "limited";

    /// <summary>The model failed or was too slow; the message was not counted.</summary>
    public const string Failed = "failed";
}
