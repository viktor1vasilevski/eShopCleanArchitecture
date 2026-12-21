using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The language model behind the shopping assistant; it reaches the shop only through the tools it is given.</summary>
public interface IAssistantModel
{
    /// <summary><c>false</c> when no model is configured: the assistant is not offered.</summary>
    bool IsEnabled { get; }

    /// <param name="conversation">Oldest first; the last turn is the customer's new message.</param>
    Task<AssistantModelReply> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, IAssistantTools tools, CancellationToken cancellationToken = default);
}
