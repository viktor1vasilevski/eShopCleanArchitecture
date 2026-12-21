using eShopMonolith.Application.Requests.Assistant;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Assistant;

public sealed class AskAssistantRequestValidator : AbstractValidator<AskAssistantRequest>
{
    public AskAssistantRequestValidator()
    {
        RuleFor(r => r.Message)
            .NotEmpty().WithMessage("Write a message.")
            .MaximumLength(AskAssistantRequest.MaxMessageLength)
            .WithMessage($"A message can be at most {AskAssistantRequest.MaxMessageLength} characters long.");

        RuleFor(r => r.History)
            .NotNull()
            .Must(h => h.Count <= AskAssistantRequest.MaxHistoryTurns)
            .WithMessage($"At most {AskAssistantRequest.MaxHistoryTurns} earlier messages are sent.");

        RuleForEach(r => r.History).ChildRules(turn =>
        {
            turn.RuleFor(t => t.Speaker).IsInEnum();
            turn.RuleFor(t => t.Text).NotEmpty().MaximumLength(AskAssistantRequest.MaxHistoryTurnLength);
        });
    }
}
