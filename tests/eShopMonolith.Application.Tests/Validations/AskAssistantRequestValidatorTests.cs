using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Validations.Assistant;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class AskAssistantRequestValidatorTests
{
    private readonly AskAssistantRequestValidator _validator = new();

    private static AssistantTurn Turn(string text = "Hi") => new(AssistantSpeaker.Customer, text);

    [Fact]
    public void A_message_with_a_short_history_is_valid() =>
        Assert.True(_validator.Validate(new AskAssistantRequest("an icon", [Turn(), Turn()])).IsValid);

    [Theory]
    [InlineData(AskAssistantRequest.MaxMessageLength, true)]
    [InlineData(AskAssistantRequest.MaxMessageLength + 1, false)]
    public void A_message_is_at_most_500_characters(int length, bool isValid) =>
        Assert.Equal(isValid, _validator.Validate(new AskAssistantRequest(new string('a', length), [])).IsValid);

    [Theory]
    [InlineData(AskAssistantRequest.MaxHistoryTurns, true)]
    [InlineData(AskAssistantRequest.MaxHistoryTurns + 1, false)]
    public void The_history_has_at_most_ten_turns(int turns, bool isValid) =>
        Assert.Equal(isValid, _validator.Validate(new AskAssistantRequest("an icon", [.. Enumerable.Repeat(Turn(), turns)])).IsValid);

    [Fact]
    public void A_long_earlier_turn_is_refused() =>
        Assert.False(_validator.Validate(
            new AskAssistantRequest("an icon", [Turn(new string('a', AskAssistantRequest.MaxHistoryTurnLength + 1))])).IsValid);

    [Fact]
    public void An_unknown_speaker_is_refused() =>
        Assert.False(_validator.Validate(new AskAssistantRequest("an icon", [new AssistantTurn((AssistantSpeaker)7, "Hi")])).IsValid);
}
