using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The shopping assistant for signed-in customers: it finds and suggests, it changes nothing.</summary>
public interface IShoppingAssistant
{
    /// <summary>A model is configured, so the shop offers the assistant.</summary>
    bool IsAvailable { get; }

    Task<Result<AssistantReply>> AskAsync(string userId, AskAssistantRequest request, CancellationToken cancellationToken = default);
}
