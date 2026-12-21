using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Settings;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Checks before the model (the request, the e-mail, the daily limit) and after it: only products a tool returned for
/// this message are shown, as cards from the database. A failed or slow model is not counted
/// (<c>docs/adr/0018-shopping-assistant.md</c>).
/// </summary>
internal sealed partial class ShoppingAssistant(
    IAssistantModel model,
    ICatalogService catalog,
    IRepository<Customer> customers,
    IRepository<AssistantUsage> usages,
    ICustomerDirectory customerDirectory,
    IUnitOfWork unitOfWork,
    IValidator<AskAssistantRequest> validator,
    ShoppingAssistantLimits limits,
    TimeProvider timeProvider,
    ShopMetrics metrics,
    ILogger<ShoppingAssistant> logger) : IShoppingAssistant
{
    public const int MaxCards = 5;

    /// <summary>Up to four calls to the model and three searches; the slowest measured answer took 19 s.</summary>
    public static readonly TimeSpan DefaultReplyTimeout = TimeSpan.FromSeconds(30);

    /// <summary><see cref="DefaultReplyTimeout"/>; shorter only in tests.</summary>
    internal TimeSpan ReplyTimeout { get; init; } = DefaultReplyTimeout;

    public bool IsAvailable => model.IsEnabled;

    public async Task<Result<AssistantReply>> AskAsync(
        string userId, AskAssistantRequest request, CancellationToken cancellationToken = default)
    {
        if (await validator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<AssistantReply>(invalid);
        if (!model.IsEnabled)
            return Result.Failure<AssistantReply>(AssistantErrors.NotAvailable);

        var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
        if (customer is null)
            return Result.Failure<AssistantReply>(AccountErrors.NotACustomer);
        if (!await customerDirectory.IsEmailConfirmedAsync(userId, cancellationToken))
            return Result.Failure<AssistantReply>(AssistantErrors.EmailNotConfirmed);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var usage = await usages.FindAsync(u => u.CustomerId == customer.Id && u.Day == today, cancellationToken);
        if (usage is not null && usage.HasReached(limits.DailyMessageLimit))
        {
            metrics.AssistantMessage(AssistantOutcomes.Limited);
            return Result.Failure<AssistantReply>(AssistantErrors.DailyLimitReached);
        }

        var tools = new AssistantTools(catalog);
        var reply = await ReplyAsync([.. request.History, new AssistantTurn(AssistantSpeaker.Customer, request.Message)], tools, cancellationToken);
        if (reply is null)
            return Result.Failure<AssistantReply>(AssistantErrors.NotAvailable);

        if (usage is null)
        {
            usage = AssistantUsage.Start(customer, today);
            usages.Add(usage);
        }

        usage.Count(limits.DailyMessageLimit);
        // The answer is already paid for; a lost count (two messages at once) is cheaper than a lost answer.
        if ((await unitOfWork.SaveChangesAsync(cancellationToken)).IsFailure)
            LogCountNotSaved();

        var remaining = usage.RemainingOf(limits.DailyMessageLimit);
        if (reply.WasFiltered)
        {
            metrics.AssistantMessage(AssistantOutcomes.Filtered);
            return Result.Success(new AssistantReply(AssistantReply.OnlyShopProducts, [], remaining));
        }

        metrics.AssistantMessage(AssistantOutcomes.Answered);
        metrics.AssistantTokens(reply.InputTokens, reply.OutputTokens);

        var cards = reply.ProductIds
            .Distinct()
            .Select(tools.CardFor)
            .OfType<CatalogProductResponse>()
            .Take(MaxCards)
            .ToList();
        return Result.Success(new AssistantReply(reply.Text, cards, remaining));
    }

    /// <summary><c>null</c> when the model failed or was too slow; never throws for the model.</summary>
    private async Task<AssistantModelReply?> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, AssistantTools tools, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(ReplyTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return await model.ReplyAsync(conversation, tools, linked.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Without the conversation: it is whatever the customer wrote.
            LogReplyFailed(ex);
            metrics.AssistantMessage(AssistantOutcomes.Failed);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The shopping assistant failed; the customer was asked to use the search.")]
    private partial void LogReplyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "An assistant message was answered but not counted (a concurrent save).")]
    private partial void LogCountNotSaved();
}
