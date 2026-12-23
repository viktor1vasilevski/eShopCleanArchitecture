using System.Data;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The shop's rules about an account; Identity does the work behind <see cref="IIdentityAccounts"/>. Identity saves
/// on its own, so where its rows and the shop's must succeed together the use case is one transaction.
/// </summary>
internal sealed class AccountService(
    IIdentityAccounts identity,
    IRepository<Customer> customers,
    IOrderRepository orders,
    IRepository<OutboxMessage> outbox,
    ICustomerDirectory customerDirectory,
    ISecurityEvents securityEvents,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IValidator<RegisterRequest> registerValidator,
    IValidator<DeleteAccountRequest> deleteValidator,
    IValidator<ConfirmEmailRequest> confirmEmailValidator,
    IValidator<ForgotPasswordRequest> forgotPasswordValidator,
    IValidator<ResetPasswordRequest> resetPasswordValidator) : IAccountService
{
    public async Task<Result> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        if (await registerValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        var nameCheck = DomainResult.Try(() => DisplayName.Create(request.DisplayName));
        if (nameCheck.IsFailure)
            return nameCheck;

        var email = request.Email.Trim();
        if (await identity.FindByEmailAsync(email, cancellationToken) is not null)
            return Result.Failure(AccountErrors.EmailTaken);

        // User, customer and e-mail in one commit. Assigned inside: a retry runs the work again from the start.
        string? userId = null;
        var registered = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The unique e-mail also catches two registrations at once.
            var created = await identity.CreateCustomerUserAsync(email, request.Password, ct);
            if (created.IsFailure)
                return created;

            userId = created.Value;
            var customer = Customer.Create(userId, request.DisplayName);
            customers.Add(customer);
            AddAccountEmail(customer.Id, userId, AccountEmailKind.ConfirmEmail);
            return await unitOfWork.SaveChangesAsync(ct);
        }, isCommitted: ct => customers.ExistsAsync(c => c.UserId == userId, ct), cancellationToken: cancellationToken);

        if (registered.IsFailure)
            return registered;

        await identity.SignInAsync(userId!, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default)
    {
        var customer = await customerDirectory.GetAsync(userId, cancellationToken);
        return customer is null
            ? Result.Failure<ProfileResponse>(AccountErrors.NotACustomer)
            : Result.Success(new ProfileResponse(customer.Email, customer.DisplayName));
    }

    public async Task<Result> DeleteCustomerAsync(string userId, DeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        if (await deleteValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        if (await identity.FindByIdAsync(userId, cancellationToken) is null)
            return Result.Failure(AccountErrors.UserNotFound);

        if (await identity.IsAdminAsync(userId, cancellationToken) || !await customers.ExistsAsync(c => c.UserId == userId, cancellationToken))
            return Result.Failure(AccountErrors.NotACustomer);

        var check = await identity.CheckPasswordAsync(userId, request.Password, cancellationToken);
        if (check == PasswordCheck.LockedOut)
            return Result.Failure(AccountErrors.LockedOut);
        if (check != PasswordCheck.Succeeded)
            return Result.Failure(AccountErrors.IncorrectPassword);

        // The open-order check is inside a Serializable transaction: its key-range lock keeps a checkout from adding an
        // order between the check and the delete (docs/architecture.md, account deletion).
        var deleted = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var customerOrders = await orders.GetForCustomerAsync(userId, ct);
            if (customerOrders.Any(o => o.IsOpen))
                return Result.Failure(OrderErrors.HasOpenOrders);

            foreach (var order in customerOrders)
                order.Anonymise();

            // The database cascades the delete, so the audit interceptor never sees those rows: one event records it.
            var customerId = await customers.FirstOrDefaultAsync(c => c.Id, filter: c => c.UserId == userId, ct);
            securityEvents.Record(AuditAction.AccountDeleted, nameof(Customer), customerId);
            var saved = await unitOfWork.SaveChangesAsync(ct);
            if (saved.IsFailure)
                return saved;

            await identity.DeleteUserAsync(userId, ct);
            return Result.Success();
        }, IsolationLevel.Serializable, isCommitted: async ct => !await customers.ExistsAsync(c => c.UserId == userId, ct), cancellationToken);

        if (deleted.IsFailure)
            return deleted;

        await identity.SignOutAsync(cancellationToken);
        return Result.Success();
    }

    public async Task ResendConfirmationAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await identity.FindByIdAsync(userId, cancellationToken);
        if (user is null || user.EmailConfirmed)
            return;

        await QueueAccountEmailAsync(user.Id, AccountEmailKind.ConfirmEmail, cancellationToken);
    }

    public async Task<Result> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken cancellationToken = default)
    {
        if (await confirmEmailValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        var user = await identity.FindByIdAsync(request.UserId, cancellationToken);
        if (user is null)
            return Result.Failure(AccountErrors.InvalidToken);
        // A second click on the same link is not an error.
        if (user.EmailConfirmed)
            return Result.Success();

        return await identity.ConfirmEmailAsync(user.Id, request.Token, cancellationToken)
            ? Result.Success()
            : Result.Failure(AccountErrors.InvalidToken);
    }

    public async Task<Result> RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        // Only the shape of the address: a failure here says nothing about whether it is registered.
        if (await forgotPasswordValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        // Every "no" below ends as a success: the page says the same for every address (no user enumeration).
        var user = await identity.FindByEmailAsync(request.Email.Trim(), cancellationToken);
        if (user is null || user.IsBlocked)
            return Result.Success();

        await QueueAccountEmailAsync(user.Id, AccountEmailKind.ResetPassword, cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        if (await resetPasswordValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        var user = await identity.FindByIdAsync(request.UserId, cancellationToken);
        if (user is null)
            return Result.Failure(AccountErrors.InvalidToken);

        var customerId = await customers.FirstOrDefaultAsync(c => (Guid?)c.Id, filter: c => c.UserId == user.Id, cancellationToken);

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The token is bound to the security stamp: used once, dead after a block or another reset. The lockout
            // stays: a reset is never a way around "blocked".
            var reset = await identity.ResetPasswordAsync(user.Id, request.Token, request.NewPassword, ct);
            if (reset.IsFailure)
                return reset;

            // The link came through the mailbox, so the address is proven as well.
            if (!user.EmailConfirmed)
                await identity.MarkEmailConfirmedAsync(user.Id, ct);

            if (customerId is not { } id)
                return Result.Success();

            // The visitor is not signed in, but the token proves who they are: the actor is that customer.
            securityEvents.Record(AuditAction.PasswordReset, nameof(Customer), id, user.Id, AuditActorKind.Customer);
            return await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Nothing if one of the same kind is waiting or was sent less than <see cref="AccountEmailMessage.MinInterval"/>
    /// ago, or for the admin.
    /// </summary>
    private async Task QueueAccountEmailAsync(string userId, AccountEmailKind kind, CancellationToken cancellationToken)
    {
        var customerId = await customers.FirstOrDefaultAsync(c => (Guid?)c.Id, filter: c => c.UserId == userId, cancellationToken);
        if (customerId is not { } id)
            return;

        var type = AccountEmailMessage.TypeFor(kind);
        var recentSince = UtcNow - AccountEmailMessage.MinInterval;
        var recent = await outbox.ExistsAsync(
            m => m.CustomerId == id && m.Type == type
                && ((m.SentAtUtc == null && m.FailedAtUtc == null) || m.SentAtUtc > recentSince),
            cancellationToken);
        if (recent)
            return;

        AddAccountEmail(id, userId, kind);
        // The only possible failure (the customer was just deleted) means no e-mail, which is right.
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Only the kind and the user id: the token is made when it is sent, so it is never stored.</summary>
    private void AddAccountEmail(Guid customerId, string userId, AccountEmailKind kind) =>
        outbox.Add(OutboxMessage.Create(
            AccountEmailMessage.TypeFor(kind), new AccountEmailMessage(kind, userId).Serialize(), customerId, UtcNow));

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
