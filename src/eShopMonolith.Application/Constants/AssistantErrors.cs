using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class AssistantErrors
{
    /// <summary>Not configured, failed or too slow: the shop's own search still works.</summary>
    public static readonly Error NotAvailable = new(
        "Assistant.NotAvailable", "The assistant is not available right now. Please try the search instead.");

    public static readonly Error DailyLimitReached = new(
        "Assistant.DailyLimitReached", "You have used today's messages to the assistant. It is available again tomorrow.");

    public static readonly Error EmailNotConfirmed = new(
        "Assistant.EmailNotConfirmed",
        "Please confirm your e-mail address to use the assistant. We sent you a link when you registered.");
}
