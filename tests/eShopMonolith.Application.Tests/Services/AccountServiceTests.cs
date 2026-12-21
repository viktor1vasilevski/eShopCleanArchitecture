using System.Data;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>
/// The account rules, tested with fakes in milliseconds.
/// The integration tests (AccountEmailTests, CustomerAccountTests, ChangePasswordTests, AuditTrailTests) still cover the
/// same flows against the real Identity and SQL Server.
/// </summary>
public sealed class AccountServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeIdentityAccounts _identity = new();
    private readonly FakeRepository<Customer> _customers = new();
    private readonly FakeOrderRepository _orders = new();
    private readonly FakeRepository<OutboxMessage> _outbox = new();
    private readonly FakeCustomerDirectory _directory = new();
    private readonly FakeSecurityEvents _events = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTimeProvider _clock = new(Now);

    private AccountService CreateService(bool validate = true) =>
        new(_identity, _customers, _orders, _outbox, _directory, _events, _unitOfWork, _clock,
            TestValidation.Use(new RegisterRequestValidator(), validate),
            TestValidation.Use(new DeleteAccountRequestValidator(), validate),
            TestValidation.Use(new ConfirmEmailRequestValidator(), validate),
            TestValidation.Use(new ForgotPasswordRequestValidator(), validate),
            TestValidation.Use(new ResetPasswordRequestValidator(), validate));

    private static RegisterRequest Register(string email = "ana@test.local", string displayName = "Ana") =>
        new(displayName, email, "Secret123!", "Secret123!");

    private (FakeIdentityAccounts.User User, Customer Customer) AddCustomer(string email = "ana@test.local")
    {
        var user = _identity.Add(email);
        var customer = Customer.Create(user.Id, "Ana");
        _customers.Items.Add(customer);
        return (user, customer);
    }

    // ---------------------------------------------------------------- registration

    [Fact]
    public async Task Registration_writes_the_customer_and_the_confirmation_email_in_one_transaction_then_signs_in()
    {
        var result = await CreateService().RegisterAsync(Register());

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_identity.Users);
        var customer = Assert.Single(_customers.Items);
        Assert.Equal(user.Id, customer.UserId);
        var email = Assert.Single(_outbox.Items);
        Assert.Equal(AccountEmailMessage.TypeFor(AccountEmailKind.ConfirmEmail), email.Type);
        Assert.Equal(customer.Id, email.CustomerId);
        Assert.Equal((IsolationLevel.ReadCommitted, true), Assert.Single(_unitOfWork.Transactions));
        Assert.Equal(user.Id, _identity.SignedIn);
    }

    [Fact]
    public async Task A_display_name_that_is_not_allowed_writes_nothing()
    {
        var result = await CreateService(validate: false).RegisterAsync(Register(displayName: " "));

        Assert.Equal(DomainErrorCodes.DisplayNameRequired, result.Error.Code);
        Assert.Empty(_identity.Users);
        Assert.Empty(_unitOfWork.Transactions);
    }

    [Fact]
    public async Task Registration_checks_the_request_first_for_example_the_repeated_password()
    {
        var result = await CreateService().RegisterAsync(Register() with { ConfirmPassword = $"Aa1!{Guid.NewGuid():N}" });

        TestValidation.AssertInvalid(result, nameof(RegisterRequest.ConfirmPassword));
        Assert.Empty(_identity.Users);
        Assert.Empty(_unitOfWork.Transactions);
    }

    [Fact]
    public async Task A_taken_email_is_refused_before_any_transaction()
    {
        _identity.Add("ana@test.local");

        var result = await CreateService().RegisterAsync(Register(email: " ana@test.local "));

        Assert.Equal(AccountErrors.EmailTaken, result.Error);
        Assert.Empty(_unitOfWork.Transactions);
    }

    [Fact]
    public async Task When_identity_refuses_the_user_the_transaction_is_not_committed_and_nobody_is_signed_in()
    {
        _identity.CreateFails = AccountErrors.RegistrationRejected(["Too short."]);

        var result = await CreateService().RegisterAsync(Register());

        Assert.Equal("Account.RegistrationRejected", result.Error.Code);
        Assert.Equal((IsolationLevel.ReadCommitted, false), Assert.Single(_unitOfWork.Transactions));
        Assert.Empty(_customers.Items);
        Assert.Null(_identity.SignedIn);
    }

    // ---------------------------------------------------------------- deletion

    [Fact]
    public async Task Deleting_anonymises_the_finished_orders_records_the_event_and_signs_out()
    {
        var (user, customer) = AddCustomer();
        var delivered = PlaceOrder(customer);
        delivered.Ship();
        delivered.Deliver();

        var result = await CreateService().DeleteCustomerAsync(user.Id, new DeleteAccountRequest(user.Password));

        Assert.True(result.IsSuccess);
        Assert.Null(delivered.CustomerId);
        Assert.Contains(user.Id, _identity.Deleted);
        Assert.Equal((AuditAction.AccountDeleted, nameof(Customer), customer.Id, (string?)null), Assert.Single(_events.Recorded));
        // Serializable: the read of the customer's orders locks their key range until the delete is committed.
        Assert.Equal((IsolationLevel.Serializable, true), Assert.Single(_unitOfWork.Transactions));
        Assert.True(_identity.SignedOut);
    }

    [Fact]
    public async Task An_account_with_an_open_order_is_not_deleted()
    {
        var (user, customer) = AddCustomer();
        PlaceOrder(customer); // Placed: on its way, it still needs the address

        var result = await CreateService().DeleteCustomerAsync(user.Id, new DeleteAccountRequest(user.Password));

        Assert.Equal(OrderErrors.HasOpenOrders, result.Error);
        Assert.Empty(_identity.Deleted);
        Assert.Empty(_events.Recorded);
        Assert.Equal((IsolationLevel.Serializable, false), Assert.Single(_unitOfWork.Transactions));
        Assert.False(_identity.SignedOut);
    }

    [Fact]
    public async Task A_wrong_password_deletes_nothing()
    {
        var (user, _) = AddCustomer();

        var result = await CreateService().DeleteCustomerAsync(user.Id, new DeleteAccountRequest("wrong"));

        Assert.Equal(AccountErrors.IncorrectPassword, result.Error);
        Assert.Empty(_unitOfWork.Transactions);
    }

    [Fact]
    public async Task A_locked_out_account_is_told_so()
    {
        var (user, _) = AddCustomer();
        user.LockedOut = true;

        var result = await CreateService().DeleteCustomerAsync(user.Id, new DeleteAccountRequest(user.Password));

        Assert.Equal(AccountErrors.LockedOut, result.Error);
    }

    [Fact]
    public async Task The_admin_cannot_delete_their_account_this_way()
    {
        var admin = _identity.Add("admin@test.local");
        admin.IsAdmin = true;

        var result = await CreateService().DeleteCustomerAsync(admin.Id, new DeleteAccountRequest(admin.Password));

        Assert.Equal(AccountErrors.NotACustomer, result.Error);
        Assert.Empty(_identity.Deleted);
    }

    // ---------------------------------------------------------------- account e-mails

    [Fact]
    public async Task A_second_reset_email_within_the_interval_is_not_queued_but_one_after_it_is()
    {
        AddCustomer();
        var service = CreateService();

        await service.RequestPasswordResetAsync(new ForgotPasswordRequest("ana@test.local"));
        _outbox.Items.Single().MarkSent(Now.UtcDateTime);
        await service.RequestPasswordResetAsync(new ForgotPasswordRequest("ana@test.local"));
        Assert.Single(_outbox.Items);

        _clock.Now += AccountEmailMessage.MinInterval + TimeSpan.FromSeconds(1);
        await service.RequestPasswordResetAsync(new ForgotPasswordRequest("ana@test.local"));
        Assert.Equal(2, _outbox.Items.Count);
    }

    [Theory]
    [InlineData("nobody@test.local")]
    [InlineData("blocked@test.local")]
    [InlineData("admin@test.local")]
    public async Task No_reset_email_for_an_unknown_address_a_blocked_customer_or_the_admin(string email)
    {
        var (blocked, _) = AddCustomer("blocked@test.local");
        blocked.IsBlocked = true;
        _identity.Add("admin@test.local").IsAdmin = true; // no Customer row

        var result = await CreateService().RequestPasswordResetAsync(new ForgotPasswordRequest(email));

        Assert.True(result.IsSuccess); // the same answer as for a customer: no user enumeration
        Assert.Empty(_outbox.Items);
    }

    [Fact]
    public async Task No_confirmation_email_for_an_address_that_is_confirmed_already()
    {
        var (user, _) = AddCustomer();

        await CreateService().ResendConfirmationAsync(user.Id);

        Assert.Empty(_outbox.Items);
    }

    [Fact]
    public async Task Confirming_twice_is_not_an_error_and_a_wrong_token_is()
    {
        var (user, _) = AddCustomer();
        user.EmailConfirmed = false;
        var service = CreateService();

        Assert.Equal(AccountErrors.InvalidToken, (await service.ConfirmEmailAsync(new ConfirmEmailRequest(user.Id, "wrong"))).Error);
        Assert.True((await service.ConfirmEmailAsync(new ConfirmEmailRequest(user.Id, user.ConfirmationToken))).IsSuccess);
        Assert.True((await service.ConfirmEmailAsync(new ConfirmEmailRequest(user.Id, "anything"))).IsSuccess);
    }

    // ---------------------------------------------------------------- reset

    [Fact]
    public async Task A_reset_confirms_the_address_and_records_the_event_with_the_customer_as_actor()
    {
        var (user, customer) = AddCustomer();
        user.EmailConfirmed = false;

        var result = await CreateService().ResetPasswordAsync(new ResetPasswordRequest(user.Id, user.ResetToken, "NewSecret1!", "NewSecret1!"));

        Assert.True(result.IsSuccess);
        Assert.Equal("NewSecret1!", user.Password);
        Assert.True(user.EmailConfirmed);
        Assert.Equal((AuditAction.PasswordReset, nameof(Customer), customer.Id, user.Id), Assert.Single(_events.Recorded));
        Assert.True(Assert.Single(_unitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task A_wrong_reset_token_changes_nothing_and_records_no_event()
    {
        var (user, _) = AddCustomer();

        var result = await CreateService().ResetPasswordAsync(new ResetPasswordRequest(user.Id, "wrong", "NewSecret1!", "NewSecret1!"));

        Assert.Equal(AccountErrors.InvalidToken, result.Error);
        Assert.Equal("Secret123!", user.Password);
        Assert.Empty(_events.Recorded);
        Assert.False(Assert.Single(_unitOfWork.Transactions).Committed);
    }

    // ---------------------------------------------------------------- every request is checked first

    [Fact]
    public async Task Deleting_without_a_password_is_refused_before_anything_is_checked()
    {
        var (user, _) = AddCustomer();

        var result = await CreateService().DeleteCustomerAsync(user.Id, new DeleteAccountRequest(""));

        TestValidation.AssertInvalid(result, nameof(DeleteAccountRequest.Password));
        Assert.Empty(_identity.Deleted);
        Assert.Empty(_unitOfWork.Transactions);
    }

    [Fact]
    public async Task A_link_without_a_token_confirms_nothing()
    {
        var (user, _) = AddCustomer();
        user.EmailConfirmed = false;

        var result = await CreateService().ConfirmEmailAsync(new ConfirmEmailRequest(user.Id, ""));

        TestValidation.AssertInvalid(result, nameof(ConfirmEmailRequest.Token));
        Assert.False(user.EmailConfirmed);
    }

    [Fact]
    public async Task A_malformed_address_gets_no_reset_email()
    {
        AddCustomer();

        var result = await CreateService().RequestPasswordResetAsync(new ForgotPasswordRequest("not an address"));

        TestValidation.AssertInvalid(result, nameof(ForgotPasswordRequest.Email));
        Assert.Empty(_outbox.Items);
    }

    [Fact]
    public async Task A_reset_with_passwords_that_differ_changes_nothing()
    {
        var (user, _) = AddCustomer();

        var result = await CreateService().ResetPasswordAsync(new ResetPasswordRequest(user.Id, user.ResetToken, "NewSecret1!", $"Aa1!{Guid.NewGuid():N}"));

        TestValidation.AssertInvalid(result, nameof(ResetPasswordRequest.ConfirmNewPassword));
        Assert.Equal("Secret123!", user.Password);
        Assert.Empty(_unitOfWork.Transactions);
    }

    // ---------------------------------------------------------------- profile

    [Fact]
    public async Task The_profile_comes_from_one_read_and_the_admin_has_none()
    {
        _directory.Summaries["u1"] = new CustomerSummaryResponse("u1", "ana@test.local", "Ana", Now.UtcDateTime, false, 0, 0, Guid.NewGuid());
        var service = CreateService();

        var profile = (await service.GetProfileAsync("u1")).Value;
        var admin = await service.GetProfileAsync("admin");

        Assert.Equal(("ana@test.local", "Ana"), (profile.Email, profile.DisplayName));
        Assert.Equal(AccountErrors.NotACustomer, admin.Error);
    }

    private Order PlaceOrder(Customer customer)
    {
        var product = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));
        var address = DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000");
        var order = Order.Place($"2026-{_orders.Items.Count:D6}", customer, address, [(product, 1, PriceQuote.Regular(10m))]);
        _orders.Items.Add(order);
        return order;
    }
}
