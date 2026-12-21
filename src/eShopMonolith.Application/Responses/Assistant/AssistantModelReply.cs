namespace eShopMonolith.Application.Responses.Assistant;

/// <summary>The model's answer, before the shop checks it.</summary>
/// <param name="ProductIds">The products the model suggests, best first. Not trusted: the use case filters them.</param>
/// <param name="WasFiltered">
/// The provider's content filter refused the message (e.g. a jailbreak attempt): no text, the shop answers itself.
/// </param>
public sealed record AssistantModelReply(
    string Text, IReadOnlyList<Guid> ProductIds, long InputTokens, long OutputTokens, bool WasFiltered = false)
{
    public static AssistantModelReply Filtered { get; } = new(string.Empty, [], 0, 0, WasFiltered: true);
}
