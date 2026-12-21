using eShopMonolith.Application.Requests.Assistant;

namespace eShopMonolith.Web.Models.Assistant;

/// <summary>What the panel sends: the new message and the conversation the browser keeps.</summary>
public sealed class AssistantMessageModel
{
    public string Message { get; set; } = string.Empty;

    public List<AssistantTurnModel> History { get; set; } = [];

    public AskAssistantRequest ToRequest() =>
        new(Message, History.Select(t => new AssistantTurn(t.Speaker, t.Text)).ToList());
}

public sealed class AssistantTurnModel
{
    public AssistantSpeaker Speaker { get; set; }

    public string Text { get; set; } = string.Empty;
}
