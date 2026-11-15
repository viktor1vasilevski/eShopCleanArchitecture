using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>Account e-mails (confirm, reset) through the outbox: the token is made when the e-mail is sent, never stored.</summary>
public sealed class AccountEmailOutboxTests : IDisposable
{
    private const string UserId = "user-ana";
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly FakeAccountEmailContent _content = new();
    private readonly TestMeterFactory _meters = new();

    public AccountEmailOutboxTests() => _content.Users[UserId] = ("ana@test.local", "Ana");

    public void Dispose() => _meters.Dispose();

    private OutboxProcessor CreateProcessor() =>
        new(_outbox, _sender, new AccountEmailComposer(_content, new FakeAccountLinks()), _unitOfWork, _clock, _meters.Metrics,
            NullLogger<OutboxProcessor>.Instance);

    private OutboxMessage Add(AccountEmailKind kind, string userId = UserId)
    {
        var message = OutboxMessage.Create(
            AccountEmailMessage.TypeFor(kind), new AccountEmailMessage(kind, userId).Serialize(), Guid.NewGuid(), Now.UtcDateTime);
        _outbox.Items.Add(message);
        return message;
    }

    [Fact]
    public async Task A_reset_email_gets_a_fresh_token_and_link_when_it_is_sent()
    {
        var message = Add(AccountEmailKind.ResetPassword);

        await CreateProcessor().ProcessDueAsync();

        var email = Assert.Single(_sender.Sent);
        Assert.Equal("ana@test.local", email.To);
        Assert.Equal(AccountEmailComposer.ResetPasswordSubject, email.Subject);
        Assert.Contains($"https://shop.test/reset?userId={UserId}&token=token-1", email.Body);
        Assert.Contains("valid for 1 hour", email.Body);
        Assert.True(message.IsSent);
    }

    [Fact]
    public async Task A_confirmation_email_links_to_the_confirm_page()
    {
        Add(AccountEmailKind.ConfirmEmail);

        await CreateProcessor().ProcessDueAsync();

        var email = Assert.Single(_sender.Sent);
        Assert.Equal(AccountEmailComposer.ConfirmEmailSubject, email.Subject);
        Assert.Contains($"https://shop.test/confirm?userId={UserId}&token=token-1", email.Body);
        Assert.Contains("valid for 3 days", email.Body);
    }

    [Fact]
    public void The_stored_message_holds_neither_a_token_nor_an_address()
    {
        var message = Add(AccountEmailKind.ResetPassword);

        Assert.Equal("AccountEmail.ResetPassword", message.Type);
        Assert.DoesNotContain("token", message.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@", message.Payload, StringComparison.Ordinal);
        Assert.Equal(new AccountEmailMessage(AccountEmailKind.ResetPassword, UserId), AccountEmailMessage.Deserialize(message.Payload));
    }

    [Fact]
    public async Task A_retry_gets_a_new_token()
    {
        var message = Add(AccountEmailKind.ResetPassword);
        _sender.FailFor.Add(AccountEmailComposer.ResetPasswordSubject);
        await CreateProcessor().ProcessDueAsync();

        _sender.FailFor.Clear();
        _clock.Now = _clock.Now.AddMinutes(1);
        await CreateProcessor().ProcessDueAsync();

        Assert.Equal(["token-1", "token-2"], _content.IssuedTokens);
        Assert.Contains("token=token-2", Assert.Single(_sender.Sent).Body, StringComparison.Ordinal);
        Assert.True(message.IsSent);
    }

    [Fact]
    public async Task An_email_that_is_not_needed_any_more_is_skipped_and_counted()
    {
        using var handled = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.outbox.messages");
        var message = Add(AccountEmailKind.ConfirmEmail, userId: "user-gone");

        var count = (await CreateProcessor().ProcessDueAsync()).Handled;

        Assert.Equal(1, count);
        Assert.Empty(_sender.Sent);
        Assert.True(message.IsSent);
        Assert.Equal(0, message.Attempts);
        Assert.Equal(OutboxOutcomes.Skipped, Assert.Single(handled.GetMeasurementSnapshot()).Tags["outcome"]);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(1, "1 hour")]
    [InlineData(5, "5 hours")]
    [InlineData(24, "1 day")]
    [InlineData(72, "3 days")]
    public void Lifespans_are_described_in_words(int hours, string expected) =>
        Assert.Equal(expected, AccountEmailComposer.Describe(TimeSpan.FromHours(hours)));

    [Fact]
    public void The_texts_of_the_messages_leave_out_the_user_and_the_token()
    {
        Assert.Equal("ConfirmEmail", new AccountEmailMessage(AccountEmailKind.ConfirmEmail, UserId).ToString());

        var details = new AccountEmailDetails("ana@test.local", "Ana", "secret-token", TimeSpan.FromHours(1)).ToString();
        Assert.DoesNotContain("ana@", details, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-token", details, StringComparison.Ordinal);
    }
}
