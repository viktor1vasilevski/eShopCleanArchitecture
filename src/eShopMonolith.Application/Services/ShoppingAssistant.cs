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
/// this message are shown, as cards from the database. A message is counted before the model is asked and given back if
/// the model fails (<c>docs/adr/0018-shopping-assistant.md</c>).
/// </summary>
internal sealed partial class ShoppingAssistant(
    IAssistantModel model,
    ICatalogService catalog,
    IRepository<Customer> customers,
    IAssistantUsageRepository usages,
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
        var counted = await CountAsync(customer.Id, today, cancellationToken);
        if (counted.IsFailure)
        {
            if (counted.Error == AssistantErrors.DailyLimitReached)
                metrics.AssistantMessage(AssistantOutcomes.Limited);
            return Result.Failure<AssistantReply>(counted.Error);
        }

        var tools = new AssistantTools(catalog);
        var reply = await ReplyAsync([.. request.History, new AssistantTurn(AssistantSpeaker.Customer, request.Message)], tools, cancellationToken);
        if (reply is null)
        {
            await GiveBackAsync(customer.Id, today);
            return Result.Failure<AssistantReply>(AssistantErrors.NotAvailable);
        }

        var remaining = counted.Value;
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

    /// <summary>
    /// Counts the message in a short transaction of its own, so nothing stays locked while the model thinks. Returns how
    /// many are left today.
    /// </summary>
    private async Task<Result<int>> CountAsync(Guid customerId, DateOnly day, CancellationToken cancellationToken)
    {
        var remaining = 0;
        var counted = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var usage = await usages.GetForCountingAsync(customerId, day, ct);
            if (usage is null)
            {
                // Loaded here, because a retried transaction starts from an empty context.
                var customer = await customers.GetByIdAsync(customerId, ct);
                if (customer is null)
                    return Result.Failure(AccountErrors.NotACustomer);

                usage = AssistantUsage.Start(customer, day);
                usages.Add(usage);
            }

            if (usage.HasReached(limits.DailyMessageLimit))
                return Result.Failure(AssistantErrors.DailyLimitReached);

            usage.Count(limits.DailyMessageLimit);
            remaining = usage.RemainingOf(limits.DailyMessageLimit);
            return await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken: cancellationToken);

        return counted.IsSuccess ? Result.Success(remaining) : Result.Failure<int>(counted.Error);
    }

    /// <summary>Not cancellable: a customer who leaves right after the failure still gets the message back.</summary>
    private async Task GiveBackAsync(Guid customerId, DateOnly day)
    {
        var givenBack = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // No counter: the customer deleted the account meanwhile.
            if (await usages.GetForCountingAsync(customerId, day, ct) is not { } usage)
                return Result.Success();

            usage.GiveBack();
            return await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken: CancellationToken.None);

        if (givenBack.IsFailure)
            LogNotGivenBack(givenBack.Error.Code);
    }

    /// <summary>
    /// <c>null</c> when the model failed, was too slow or answered without text; never throws for the model. A customer
    /// who leaves while it thinks is an exception, and the message stays counted: the model was asked.
    /// </summary>
    private async Task<AssistantModelReply?> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, AssistantTools tools, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(ReplyTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var reply = await model.ReplyAsync(conversation, tools, linked.Token);
            if (reply.WasFiltered || !string.IsNullOrWhiteSpace(reply.Text))
                return reply;

            // Shown, it would be an empty turn in the history, and every next message would be refused.
            LogReplyWithoutText();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Without the conversation: it is whatever the customer wrote.
            LogReplyFailed(ex);
        }

        metrics.AssistantMessage(AssistantOutcomes.Failed);
        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The shopping assistant failed; the customer was asked to use the search.")]
    private partial void LogReplyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The shopping assistant's model answered without text; the customer was asked to use the search.")]
    private partial void LogReplyWithoutText();

    [LoggerMessage(Level = LogLevel.Warning, Message = "A message the assistant could not answer stayed counted ({ErrorCode}).")]
    private partial void LogNotGivenBack(string errorCode);
}
