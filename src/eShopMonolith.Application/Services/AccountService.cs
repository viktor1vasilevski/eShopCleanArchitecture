using System.Data;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The shop's rules about a customer's account (Phase 21: moved here from Infrastructure). Identity does the account
/// work behind <see cref="IIdentityAccounts"/>; this class decides <b>when</b>:
/// <list type="bullet">
/// <item>registration writes the user, the customer and the confirmation e-mail together – or nothing;</item>
/// <item>an account with an open order cannot be deleted; the finished ones are anonymised first;</item>
/// <item>at most one account e-mail of a kind every <see cref="AccountEmailMessage.MinInterval"/>, never one for a
/// blocked customer or the admin, and the answer never tells whether an address is registered;</item>
/// <item>a reset link proves the mailbox, so it confirms the address as well.</item>
/// </list>
/// Identity saves on its own; where that and the shop's rows must succeed together, the use case runs as one
/// transaction (<see cref="IUnitOfWork.ExecuteInTransactionAsync"/>).
/// </summary>
internal sealed class AccountService(
    IIdentityAccounts identity,
    IRepository<Customer> customers,
    IOrderRepository orders,
    IRepository<OutboxMessage> outbox,
    ICustomerDirectory customerDirectory,
    ISecurityEvents securityEvents,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IAccountService
{
    public async Task<Result> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        // Check the display name before anything is written.
        var nameCheck = DomainResult.Try(() => DisplayName.Create(request.DisplayName));
        if (nameCheck.IsFailure)
            return nameCheck;

        var email = request.Email.Trim();
        if (await identity.FindByEmailAsync(email, cancellationToken) is not null)
            return Result.Failure(AccountErrors.EmailTaken);

        // Identity saves the user (and the role) itself, so the customer and the e-mail would be a second save: one
        // transaction makes the three one commit. Assigned inside – a retry runs the work again from the start.
        string? userId = null;
        var registered = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Always the Customer role (the port has no other). The unique e-mail also catches two registrations at once.
            var created = await identity.CreateCustomerUserAsync(email, request.Password, ct);
            if (created.IsFailure)
                return created;

            userId = created.Value;
            var customer = Customer.Create(userId, request.DisplayName);
            customers.Add(customer);
            // The confirmation e-mail, in the same transaction (outbox): no account without its e-mail, and no e-mail
            // for an account that was not saved.
            AddAccountEmail(customer.Id, userId, AccountEmailKind.ConfirmEmail);
            return await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken: cancellationToken);

        if (registered.IsFailure)
            return registered;

        await identity.SignInAsync(userId!, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default)
    {
        // One query over Identity and the shop's table (the directory joins them).
        var customer = await customerDirectory.GetAsync(userId, cancellationToken);
        return customer is null
            ? Result.Failure<ProfileResponse>(AccountErrors.NotACustomer)
            : Result.Success(new ProfileResponse(customer.Email, customer.DisplayName));
    }

    public async Task<Result> DeleteCustomerAsync(string userId, DeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        if (await identity.FindByIdAsync(userId, cancellationToken) is null)
            return Result.Failure(AccountErrors.UserNotFound);

        if (await identity.IsAdminAsync(userId, cancellationToken) || !await customers.ExistsAsync(c => c.UserId == userId, cancellationToken))
            return Result.Failure(AccountErrors.NotACustomer);

        var check = await identity.CheckPasswordAsync(userId, request.Password, cancellationToken);
        if (check == PasswordCheck.LockedOut)
            return Result.Failure(AccountErrors.LockedOut);
        if (check != PasswordCheck.Succeeded)
            return Result.Failure(AccountErrors.IncorrectPassword);

        // One transaction: check for open orders, anonymise the finished ones, then delete the user. The database
        // cascades the delete to the customer, their basket and their reviews, and sets Orders.CustomerId to NULL.
        // The check is INSIDE the transaction, and the transaction is Serializable: reading the customer's orders takes a
        // key-range lock (index IX_Orders_CustomerId), so a checkout cannot add an order between the check and the delete
        // – it waits, and then fails because the customer is gone. Checked outside, an order placed a moment too late
        // would have hit Anonymise() on an open order and ended as an exception page.
        var deleted = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var customerOrders = await orders.GetForCustomerAsync(userId, ct);
            // An order on its way still needs the customer's address.
            if (customerOrders.Any(o => o.IsOpen))
                return Result.Failure(OrderErrors.HasOpenOrders);

            foreach (var order in customerOrders)
                order.Anonymise();

            // The database cascades the delete to the customer, the basket and the reviews – the audit interceptor never
            // sees those rows, so the deletion is recorded as one event. Its actor (the customer) becomes NULL with the
            // rest of their entries when the user row goes (SET NULL).
            var customerId = await customers.FirstOrDefaultAsync(c => c.Id, filter: c => c.UserId == userId, ct);
            securityEvents.Record(AuditAction.AccountDeleted, nameof(Customer), customerId);
            var saved = await unitOfWork.SaveChangesAsync(ct);
            if (saved.IsFailure)
                return saved;

            await identity.DeleteUserAsync(userId, ct);
            return Result.Success();
        }, IsolationLevel.Serializable, cancellationToken);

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

    public async Task RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        // Every "no" below ends silently: the page says the same for every address (no user enumeration). The work is
        // small either way – at most one INSERT – so the response time does not tell much either.
        var user = await identity.FindByEmailAsync(request.Email.Trim(), cancellationToken);
        if (user is null || user.IsBlocked)
            return;

        await QueueAccountEmailAsync(user.Id, AccountEmailKind.ResetPassword, cancellationToken);
    }

    public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var user = await identity.FindByIdAsync(request.UserId, cancellationToken);
        if (user is null)
            return Result.Failure(AccountErrors.InvalidToken);

        var customerId = await customers.FirstOrDefaultAsync(c => (Guid?)c.Id, filter: c => c.UserId == user.Id, cancellationToken);

        // The new password, the confirmed address and the security event: all or nothing.
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Checks the token first (bound to the security stamp: used once, dead after a block or another reset), then
            // the password policy; on success a new security stamp ends every other session. The lockout stays as it is:
            // a reset is never a way around "blocked".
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
    /// Queues an account e-mail for a customer – unless one of the same kind is still waiting or was sent less than
    /// <see cref="AccountEmailMessage.MinInterval"/> ago. Not a customer (the admin): nothing.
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
        // A failure here is not expected (a new row); the only possible one – the customer was deleted a moment ago –
        // simply means no e-mail, which is right, and the caller answers the same either way.
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The outbox message holds only the kind and the user id – the token is made when it is sent.</summary>
    private void AddAccountEmail(Guid customerId, string userId, AccountEmailKind kind) =>
        outbox.Add(OutboxMessage.Create(
            AccountEmailMessage.TypeFor(kind), new AccountEmailMessage(kind, userId).Serialize(), customerId, UtcNow));

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
