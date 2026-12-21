using System.Collections.Concurrent;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;

namespace eShopMonolith.TestSupport;

/// <summary>
/// A stand-in for the chat model, so the assistant runs through the real tools, database and page without network or
/// cost. By default it searches for the customer's message and suggests what it found; a test scripts other answers for
/// a message of its own (tests share one app).
/// </summary>
public sealed class FakeAssistantModel : IAssistantModel
{
    public const string DefaultText = "Here is what I found.";

    private readonly ConcurrentDictionary<string, Func<IAssistantTools, CancellationToken, Task<AssistantModelReply>>> _scripts = new();
    private readonly ConcurrentQueue<string> _messages = new();

    public bool IsEnabled => true;

    /// <summary>Every customer message the model was asked about (the last turn of each conversation).</summary>
    public IReadOnlyCollection<string> Messages => _messages;

    /// <summary>The answer to exactly this message. Use a unique message per test.</summary>
    public void Script(string message, Func<IAssistantTools, CancellationToken, Task<AssistantModelReply>> reply) =>
        _scripts[message] = reply;

    public Task<AssistantModelReply> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, IAssistantTools tools, CancellationToken cancellationToken = default)
    {
        var message = conversation[^1].Text;
        _messages.Enqueue(message);

        return _scripts.TryGetValue(message, out var reply)
            ? reply(tools, cancellationToken)
            : SuggestSearchResultsAsync(message, tools, cancellationToken);
    }

    private static async Task<AssistantModelReply> SuggestSearchResultsAsync(
        string query, IAssistantTools tools, CancellationToken cancellationToken)
    {
        var found = await tools.SearchProductsAsync(query, null, null, false, cancellationToken);
        return new AssistantModelReply(DefaultText, [.. found.Select(p => p.Id)], 1_800, 75);
    }
}
