using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// What is left when something fails half-way: a commit without an answer, a second step that fails, a change Identity
/// refuses, a save that fails in the middle of an outbox round.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class FailurePathTests(EShopWebApplicationFactory factory)
{
    private const string OAuthTable = "OpenIddictAuthorizations";

    private static readonly CheckoutRequest Address = new("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000", PaymentMethod.OnDelivery);

    // ---- A commit without an answer ----

    [Fact]
    public async Task A_checkout_whose_commit_answer_is_lost_still_reports_its_order()
    {
        var (userId, productId) = await CustomerWithBasketAsync();
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var placed = await InRequestAsync<ICheckoutService, Result<Guid>>(s => s.PlaceOrderAsync(userId, Address));

        Assert.True(fault.Fired);
        Assert.True(placed.IsSuccess, placed.IsFailure ? placed.Error.Message : null);
        Assert.Equal([placed.Value], await OrderIdsOfAsync(userId));
        Assert.Equal(3, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_checkout_whose_commit_did_not_happen_is_placed_by_the_retry()
    {
        var (userId, productId) = await CustomerWithBasketAsync();
        var fault = factory.DatabaseFaults.FailBeforeCommit();

        var placed = await InRequestAsync<ICheckoutService, Result<Guid>>(s => s.PlaceOrderAsync(userId, Address));

        Assert.True(fault.Fired);
        Assert.True(placed.IsSuccess, placed.IsFailure ? placed.Error.Message : null);
        Assert.Equal([placed.Value], await OrderIdsOfAsync(userId));
        Assert.Equal(3, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_customers_cancel_whose_commit_answer_is_lost_is_a_success()
    {
        var (userId, productId, orderId) = await PlacedOrderAsync();
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var cancelled = await InRequestAsync<IOrderService, Result>(s => s.CancelAsync(userId, orderId));

        Assert.True(fault.Fired);
        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Message : null);
        Assert.Equal(5, await StockOfAsync(productId));
    }

    [Fact]
    public async Task An_admins_cancel_whose_commit_answer_is_lost_is_a_success()
    {
        var (_, productId, orderId) = await PlacedOrderAsync();
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var cancelled = await InRequestAsync<IOrderAdminService, Result>(s => s.CancelAsync(orderId));

        Assert.True(fault.Fired);
        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Message : null);
        Assert.Equal(5, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Added_stock_whose_commit_answer_is_lost_is_added_once()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), stock: 5);
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var added = await InRequestAsync<IProductService, Result<StockAddedResponse>>(s => s.AddStockAsync(productId, new AddStockRequest(20)));

        Assert.True(fault.Fired);
        Assert.Equal(25, added.Value.Stock);
        Assert.Equal(25, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Added_stock_whose_commit_did_not_happen_is_added_by_the_retry()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), stock: 5);
        var fault = factory.DatabaseFaults.FailBeforeCommit();

        var added = await InRequestAsync<IProductService, Result<StockAddedResponse>>(s => s.AddStockAsync(productId, new AddStockRequest(20)));

        Assert.True(fault.Fired);
        Assert.Equal(25, added.Value.Stock);
        Assert.Equal(25, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_registration_whose_commit_answer_is_lost_is_a_success()
    {
        var email = $"lost-{Guid.NewGuid():N}@test.local";
        var password = NewPassword();
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var registered = await InRequestAsync<IAccountService, Result>(
            s => s.RegisterAsync(new RegisterRequest("Lost Answer", email, password, password)));

        Assert.True(fault.Fired);
        Assert.True(registered.IsSuccess, registered.IsFailure ? registered.Error.Message : null);
        Assert.NotNull(await UserAsync(email));
    }

    [Fact]
    public async Task An_account_deletion_whose_commit_answer_is_lost_is_a_success()
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = (await UserAsync(customer.Email))!.Id;
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var deleted = await InRequestAsync<IAccountService, Result>(
            s => s.DeleteCustomerAsync(userId, new DeleteAccountRequest(customer.Password)));

        Assert.True(fault.Fired);
        Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Message : null);
        Assert.Null(await UserAsync(customer.Email));
    }

    [Fact]
    public async Task A_password_change_whose_commit_answer_is_lost_is_a_success()
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = (await UserAsync(customer.Email))!.Id;
        var newPassword = NewPassword();
        var fault = factory.DatabaseFaults.LoseCommitAnswer();

        var changed = await InRequestAsync<ICredentialService, Result>(
            s => s.ChangePasswordAsync(userId, new ChangePasswordRequest(customer.Password, newPassword, newPassword)));

        Assert.True(fault.Fired);
        Assert.True(changed.IsSuccess, changed.IsFailure ? changed.Error.Message : null);
        Assert.True(await HasPasswordAsync(customer.Email, newPassword));
    }

    // ---- The second step fails: the first must not stay ----

    [Fact]
    public async Task The_password_stays_when_the_oauth_connections_cannot_be_ended()
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = (await UserAsync(customer.Email))!.Id;
        var newPassword = NewPassword();
        var fault = factory.DatabaseFaults.FailUpdateOf(OAuthTable);

        await Assert.ThrowsAsync<InvalidOperationException>(() => InRequestAsync<ICredentialService, Result>(
            s => s.ChangePasswordAsync(userId, new ChangePasswordRequest(customer.Password, newPassword, newPassword))));

        Assert.True(fault.Fired);
        Assert.True(await HasPasswordAsync(customer.Email, customer.Password));
    }

    [Fact]
    public async Task The_authenticator_stays_when_the_oauth_connections_cannot_be_ended()
    {
        var (email, _, key) = await factory.CreateAdminAsync();
        var userId = (await UserAsync(email))!.Id;
        var fault = factory.DatabaseFaults.FailUpdateOf(OAuthTable);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InRequestAsync<ITwoFactorService, Result>(s => s.ResetAuthenticatorAsync(userId)));

        Assert.True(fault.Fired);
        Assert.True((await UserAsync(email))!.TwoFactorEnabled);
        Assert.Equal(key, await AuthenticatorKeyAsync(email));
    }

    [Fact]
    public async Task The_security_stamp_stays_when_the_oauth_connections_cannot_be_ended()
    {
        var (email, _, _) = await factory.CreateAdminAsync();
        var before = (await UserAsync(email))!;
        var fault = factory.DatabaseFaults.FailUpdateOf(OAuthTable);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InRequestAsync<ITwoFactorService, Result>(s => s.ForgetRememberedDevicesAsync(before.Id)));

        Assert.True(fault.Fired);
        Assert.Equal(before.SecurityStamp, (await UserAsync(email))!.SecurityStamp);
    }

    [Fact]
    public async Task A_customer_is_not_blocked_when_their_sessions_cannot_be_ended()
    {
        var customer = await factory.RegisterCustomerAsync();
        var before = (await UserAsync(customer.Email))!;
        // Blocking saves the user three times; the last one is the new security stamp.
        var fault = factory.DatabaseFaults.FailUpdateOf("AspNetUsers", occurrence: 3);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            InRequestAsync<ICustomerDirectory, Result>(s => s.SetBlockedAsync(before.Id, blocked: true)));

        Assert.True(fault.Fired);
        var after = (await UserAsync(customer.Email))!;
        Assert.Null(after.LockoutEnd);
        Assert.Equal(before.SecurityStamp, after.SecurityStamp);
    }

    // ---- Identity refuses the change ----

    [Fact]
    public async Task Turning_two_factor_on_reports_a_change_that_identity_refused()
    {
        var (email, _, _) = await factory.CreateAdminAsync(withTwoFactor: false);
        var key = await NewAuthenticatorKeyAsync(email);

        var enabled = await WithOutdatedUserAsync<ITwoFactorService, Result<IReadOnlyList<string>>>(
            email, (service, userId) => service.EnableAsync(userId, new EnableTwoFactorRequest(Totp.Code(key))));

        Assert.True(enabled.IsFailure);
        Assert.Equal(CommonErrors.ConcurrencyConflict, enabled.Error);
        Assert.False((await UserAsync(email))!.TwoFactorEnabled);
    }

    [Fact]
    public async Task New_recovery_codes_report_a_change_that_identity_refused()
    {
        var (email, _, _) = await factory.CreateAdminAsync();

        var renewed = await WithOutdatedUserAsync<ITwoFactorService, Result<IReadOnlyList<string>>>(
            email, (service, userId) => service.RenewRecoveryCodesAsync(userId));

        Assert.True(renewed.IsFailure);
        Assert.Equal(CommonErrors.ConcurrencyConflict, renewed.Error);
    }

    [Fact]
    public async Task An_authenticator_reset_reports_a_change_that_identity_refused()
    {
        var (email, _, key) = await factory.CreateAdminAsync();

        var reset = await WithOutdatedUserAsync<ITwoFactorService, Result>(email, (service, userId) => service.ResetAuthenticatorAsync(userId));

        Assert.True(reset.IsFailure);
        Assert.Equal(CommonErrors.ConcurrencyConflict, reset.Error);
        Assert.Equal(key, await AuthenticatorKeyAsync(email));
    }

    [Fact]
    public async Task Forgetting_the_devices_reports_a_change_that_identity_refused()
    {
        var (email, _, _) = await factory.CreateAdminAsync();

        var forgotten = await WithOutdatedUserAsync<ITwoFactorService, Result>(email, (service, userId) => service.ForgetRememberedDevicesAsync(userId));

        Assert.True(forgotten.IsFailure);
        Assert.Equal(CommonErrors.ConcurrencyConflict, forgotten.Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Blocking_and_unblocking_report_a_change_that_identity_refused(bool blocked)
    {
        var customer = await factory.RegisterCustomerAsync();

        var result = await WithOutdatedUserAsync<ICustomerDirectory, Result>(
            customer.Email, (directory, userId) => directory.SetBlockedAsync(userId, blocked));

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    // ---- A save that fails in the middle of an outbox round ----

    [Fact]
    public async Task A_message_deleted_while_it_was_sent_does_not_stop_the_next_one_from_being_saved()
    {
        var leaving = await factory.RegisterCustomerAsync();
        var staying = await factory.RegisterCustomerAsync();
        var deletedId = await AddFutureMessageAsync(leaving.Email);
        var keptId = await AddFutureMessageAsync(staying.Email);

        await using var round = factory.Services.CreateAsyncScope();
        var outbox = round.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var unitOfWork = round.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var deleted = (await outbox.GetByIdAsync(deletedId))!;
        var kept = (await outbox.GetByIdAsync(keptId))!;
        var leavingId = (await UserAsync(leaving.Email))!.Id;
        Assert.True((await InRequestAsync<IAccountService, Result>(
            s => s.DeleteCustomerAsync(leavingId, new DeleteAccountRequest(leaving.Password)))).IsSuccess);

        deleted.MarkSent(DateTime.UtcNow);
        Assert.Equal(CommonErrors.ConcurrencyConflict, (await unitOfWork.SaveChangesAsync()).Error);
        outbox.Forget(deleted);
        kept.MarkSent(DateTime.UtcNow);

        Assert.True((await unitOfWork.SaveChangesAsync()).IsSuccess);
        Assert.True(await factory.WithServiceAsync<IOutboxRepository, bool>(o => o.ExistsAsync(m => m.Id == keptId && m.SentAtUtc != null)));
    }

    // ---- Helpers ----

    /// <summary>In a scope of its own with an <see cref="HttpContext"/>, because the use case signs somebody in or out.</summary>
    private async Task<TResult> InRequestAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = factory.Services.CreateAsyncScope();
        StartRequest(scope.ServiceProvider);
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>The request has read the user already when somebody else (another tab) changes them.</summary>
    private async Task<TResult> WithOutdatedUserAsync<TService, TResult>(string email, Func<TService, string, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = factory.Services.CreateAsyncScope();
        StartRequest(scope.ServiceProvider);
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(email))!;

        Assert.True(await factory.WithServiceAsync<UserManager<AppUser>, bool>(async users =>
            (await users.UpdateAsync((await users.FindByEmailAsync(email))!)).Succeeded));

        return await action(scope.ServiceProvider.GetRequiredService<TService>(), user.Id);
    }

    // Not async: the accessor is async-local, and a change inside an async method would not reach the caller.
    private static void StartRequest(IServiceProvider services) =>
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = services };

    private async Task<(string UserId, Guid ProductId)> CustomerWithBasketAsync()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), stock: 5);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);
        return ((await UserAsync(customer.Email))!.Id, productId);
    }

    private async Task<(string UserId, Guid ProductId, Guid OrderId)> PlacedOrderAsync()
    {
        var (userId, productId) = await CustomerWithBasketAsync();
        var placed = await InRequestAsync<ICheckoutService, Result<Guid>>(s => s.PlaceOrderAsync(userId, Address));
        return (userId, productId, placed.Value);
    }

    private async Task<Guid> AddFutureMessageAsync(string email)
    {
        // Due next year, so the app's own background work never claims it.
        var due = DateTime.UtcNow.AddYears(1);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customerId = await db.Customers.Where(c => db.Users.Any(u => u.Id == c.UserId && u.Email == email)).Select(c => c.Id).SingleAsync();
        var payload = new OrderEventMessage(OrderEventType.Placed, Guid.NewGuid(), "future", email, "Ana", 1m, due).Serialize();
        var message = OutboxMessage.Create(OrderEventMessage.MessageType, payload, customerId, due);
        db.Add(message);
        await db.SaveChangesAsync();
        return message.Id;
    }

    private Task<List<Guid>> OrderIdsOfAsync(string userId) =>
        factory.WithServiceAsync<AppDbContext, List<Guid>>(db =>
            db.Set<Order>().Where(o => o.Customer!.UserId == userId && o.Status == OrderStatus.Placed).Select(o => o.Id).ToListAsync());

    private async Task<int> StockOfAsync(Guid productId) =>
        (await factory.WithServiceAsync<IProductService, Result<ProductResponse>>(s => s.GetByIdAsync(productId))).Value.Stock;

    private Task<AppUser?> UserAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, AppUser?>(users => users.FindByEmailAsync(email));

    private Task<bool> HasPasswordAsync(string email, string password) =>
        factory.WithServiceAsync<UserManager<AppUser>, bool>(async users =>
            await users.CheckPasswordAsync((await users.FindByEmailAsync(email))!, password));

    private Task<string?> AuthenticatorKeyAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, string?>(async users =>
            await users.GetAuthenticatorKeyAsync((await users.FindByEmailAsync(email))!));

    private async Task<string> NewAuthenticatorKeyAsync(string email)
    {
        await factory.WithServiceAsync<UserManager<AppUser>, IdentityResult>(async users =>
            await users.ResetAuthenticatorKeyAsync((await users.FindByEmailAsync(email))!));
        return (await AuthenticatorKeyAsync(email))!;
    }

    private static string NewPassword() => $"Bb2@{Guid.NewGuid():N}";
}
