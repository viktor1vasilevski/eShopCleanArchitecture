namespace eShopMonolith.Web.Models.Assistant;

/// <summary>The panel's JSON: plain text and ready-made links, so the script builds no URL itself.</summary>
public sealed record AssistantAnswerModel(string Text, IReadOnlyList<AssistantCardModel> Products, int RemainingToday);

/// <param name="Price">Formatted in the shop's culture, like the pages.</param>
/// <param name="OldPrice">The price before a discount, or <c>null</c> without one.</param>
public sealed record AssistantCardModel(
    string Name, string Url, string? ImageUrl, string Price, string? OldPrice, bool IsInStock);

public sealed record AssistantErrorModel(string Message);
