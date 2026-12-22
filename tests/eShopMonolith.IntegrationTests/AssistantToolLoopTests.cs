using eShopMonolith.Infrastructure.AzureOpenAi;
using Microsoft.Extensions.AI;

namespace eShopMonolith.IntegrationTests;

/// <summary>What one message may cost: the loop around the model stops even if the model never does. No app, no Docker.</summary>
public sealed class AssistantToolLoopTests
{
    [Fact]
    public async Task A_model_that_keeps_asking_for_tools_is_called_four_times()
    {
        using var model = new NeverSatisfiedModel();
        using var client = AzureOpenAiClients.WithToolLoop(model);
        var searches = 0;
        var options = new ChatOptions { Tools = [AIFunctionFactory.Create(() => ++searches, "search")] };

        await client.GetResponseAsync("an icon", options);

        Assert.Equal(4, model.Calls);
        Assert.Equal(3, searches);
    }

    private sealed class NeverSatisfiedModel : IChatClient
    {
        public int Calls { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(new ChatResponse(
                new ChatMessage(ChatRole.Assistant, [new FunctionCallContent($"call-{Calls}", "search")])));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
