using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using static eShopMonolith.Application.Tests.Services.PaymentTestShop;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>The bank says "look at this payment". Success = it need not say it again.</summary>
public sealed class PaymentNotificationServiceTests : IDisposable
{
    private static readonly PaymentNotification Message = new(new Dictionary<string, string>(), "{}"u8.ToArray());

    private readonly PaymentTestShop _shop = new();

    public void Dispose() => _shop.Dispose();

    private Task<Result> TellAsync(string? reference)
    {
        _shop.Reader.Answer = Result.Success(reference);
        return _shop.Notifications.HandleAsync(Message);
    }

    [Fact]
    public async Task An_approved_payment_is_taken_although_the_customer_never_came_back()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();

        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
        Assert.Equal([OrderEventType.Placed], _shop.Emails);
    }

    [Fact]
    public async Task The_message_proves_nothing_the_bank_is_asked()
    {
        var (order, purchase) = await _shop.StartAsync();

        // Nothing to repeat: an order nobody pays is the background work's.
        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
    }

    [Fact]
    public async Task Told_twice_the_money_is_taken_once_and_one_email_goes_out()
    {
        var (_, purchase) = await _shop.StartAsync();
        purchase.Approve();

        await TellAsync(purchase.Reference);
        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal(1, purchase.Captures);
        Assert.Single(_shop.Emails);
    }

    [Fact]
    public async Task A_finished_payment_is_not_asked_about_again()
    {
        var (_, purchase) = await _shop.PayAsync();
        purchase.Error = PaymentErrors.ProviderUnavailable;

        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);
    }

    [Fact]
    public async Task A_payment_the_bank_checked_goes_through_with_its_second_message()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Pending;
        purchase.Approve();
        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));

        purchase.Complete();
        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
    }

    // ---- The order was cancelled meanwhile ----

    [Fact]
    public async Task For_a_cancelled_order_no_money_is_taken()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        order.Cancel();

        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal(0, purchase.Captures);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public async Task Money_taken_before_the_cancel_goes_back()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        purchase.LosesCaptureAnswer = true;
        await _shop.Payments.ConfirmAsync(UserId, order.Id);
        order.Cancel();

        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Refunded), StateOf(order));
        Assert.Equal(60m, purchase.Refunded);
    }

    // ---- Nothing to do ----

    [Fact]
    public async Task A_message_that_asks_for_nothing_is_done() => Assert.True((await TellAsync(null)).IsSuccess);

    [Fact]
    public async Task A_payment_of_another_shop_with_the_same_keys_is_not_a_problem()
    {
        Assert.True((await TellAsync("P-elsewhere")).IsSuccess);

        Assert.Empty(_shop.LoggedWarnings);
    }

    [Fact]
    public async Task A_payment_of_another_provider_is_left_alone()
    {
        var order = _shop.PlaceOnline(provider: "OtherBank");
        order.Payment!.RecordStart("P-1", "https://other.test/pay");

        Assert.True((await TellAsync("P-1")).IsSuccess);

        // Asking our bank about it would leave a warning.
        Assert.Empty(_shop.LoggedWarnings);
    }

    // ---- What a repeated message cannot repair is not asked for again ----

    [Fact]
    public async Task The_wrong_amount_raises_one_alarm_not_one_for_every_repetition()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Amount = 1m;
        purchase.Approve();

        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal(OrderStatus.AwaitingPayment, order.Status);
        Assert.Single(_shop.LoggedErrors);
    }

    [Fact]
    public async Task An_answer_that_does_not_help_is_left_to_the_background_work()
    {
        var (_, purchase) = await _shop.StartAsync();
        purchase.Error = PaymentErrors.ProviderRejected;

        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);
    }

    // ---- Send it again ----

    [Fact]
    public async Task When_the_bank_does_not_answer_the_message_must_come_again()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        purchase.Error = PaymentErrors.ProviderUnavailable;
        Assert.Equal(PaymentErrors.ProviderUnavailable, (await TellAsync(purchase.Reference)).Error);

        purchase.Error = null;
        Assert.True((await TellAsync(purchase.Reference)).IsSuccess);

        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Fact]
    public async Task When_the_payment_cannot_be_saved_the_message_must_come_again()
    {
        var (_, purchase) = await _shop.StartAsync();
        purchase.Approve();
        _shop.UnitOfWork.NextResult = Result.Failure(CommonErrors.Duplicate);

        var told = await TellAsync(purchase.Reference);

        Assert.True(told.IsFailure);
        Assert.NotEmpty(_shop.LoggedWarnings);
    }

    // ---- Who is speaking ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_message_that_is_not_confirmed_changes_nothing(bool isForgery)
    {
        var error = isForgery ? PaymentErrors.NotificationNotGenuine : PaymentErrors.ProviderUnavailable;
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        _shop.Reader.Answer = Result.Failure<string?>(error);

        Assert.Equal(error, (await _shop.Notifications.HandleAsync(Message)).Error);

        Assert.Equal(0, purchase.Captures);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
    }

    [Fact]
    public async Task Not_set_up_nothing_is_read()
    {
        _shop.Reader.IsEnabled = false;

        Assert.False(_shop.Notifications.IsAvailable);
        Assert.Equal(PaymentErrors.NotAvailable, (await _shop.Notifications.HandleAsync(Message)).Error);
    }

    [Fact]
    public void The_message_does_not_show_its_content_in_a_log()
    {
        var message = new PaymentNotification(new Dictionary<string, string> { ["x"] = "secret" }, "ana@test.local"u8.ToArray());

        Assert.Equal("14 bytes", message.ToString());
    }
}
