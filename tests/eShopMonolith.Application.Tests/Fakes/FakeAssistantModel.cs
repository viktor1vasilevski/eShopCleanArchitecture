using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>A model the test scripts: <see cref="Reply"/> gets the conversation and the tools, as the real one does.</summary>
internal sealed class FakeAssistantModel : IAssistantModel
{
    public bool IsEnabled { get; set; } = true;

    public Func<IReadOnlyList<AssistantTurn>, IAssistantTools, CancellationToken, Task<AssistantModelReply>> Reply { get; set; } =
        (_, _, _) => Task.FromResult(new AssistantModelReply("Hello.", [], 100, 10));

    public List<IReadOnlyList<AssistantTurn>> Conversations { get; } = [];

    public Task<AssistantModelReply> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, IAssistantTools tools, CancellationToken cancellationToken = default)
    {
        Conversations.Add(conversation);
        return Reply(conversation, tools, cancellationToken);
    }

    /// <summary>Searches for <paramref name="query"/> and suggests what the search found, plus <paramref name="extraIds"/>.</summary>
    public void SuggestSearchResults(string query, params Guid[] extraIds) =>
        Reply = async (_, tools, cancellationToken) =>
        {
            var found = await tools.SearchProductsAsync(query, null, null, false, cancellationToken);
            return new AssistantModelReply("Here is what I found.", [.. found.Select(p => p.Id), .. extraIds], 1_800, 75);
        };
}
