using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;

namespace eShopMonolith.Infrastructure.Assistant;

/// <summary>No model configured: the shop does not offer the assistant, so nothing calls it.</summary>
internal sealed class DisabledAssistantModel : IAssistantModel
{
    public bool IsEnabled => false;

    public Task<AssistantModelReply> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, IAssistantTools tools, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("The shopping assistant is not configured.");
}
