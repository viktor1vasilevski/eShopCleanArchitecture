using System.Data;
using System.Diagnostics;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Order;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.TestSupport;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace eShopMonolith.Application.Tests.Services;

public sealed class CheckoutServiceTests : IDisposable
{
    private const string UserId = "user-ana";
    private static readonly CheckoutRequest Address = new("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000", PaymentMethod.OnDelivery);

    private readonly FakeBasketRepository _baskets = new();
    private readonly FakeOrderRepository _orders = new();
    private readonly FakeRepository<Customer> _customers = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeRepository<Discount> _discounts = new();
    private readonly Customer _ana = Customer.Create(UserId, "Ana");
    private readonly Product _lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));

    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeCustomerDirectory _directory = new();
    private readonly FakePaymentGateway _bank = new();

    public CheckoutServiceTests()
    {
        _customers.Items.Add(_ana);
        _directory.Contacts[_ana.Id] = new CustomerContact("ana@test.local", "Ana");
    }

    private readonly TestMeterFactory _meters = new();

    public void Dispose() => _meters.Dispose();

    private CheckoutService CreateService(bool validate = true) =>
        new(_baskets, _orders, _customers, new ProductPricing(_discounts, TimeProvider.System),
            new OrderEventRecorder(_outbox, _directory, TimeProvider.System), _directory, _bank, _unitOfWork, _meters.Metrics,
            TestValidation.Use(new CheckoutRequestValidator(), validate));

    [Fact]
    public async Task A_placed_order_is_counted()
    {
        using var placed = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.placed");
        BasketWith(1);

        await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal(1, Assert.Single(placed.GetMeasurementSnapshot()).Value);
    }

    [Fact]
    public async Task A_failed_checkout_is_not_counted_and_marks_its_span_as_failed()
    {
        using var placed = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.placed");
        using var spans = new ActivityCollector(ShopTelemetry.Name);

        var result = await CreateService().PlaceOrderAsync(UserId, Address); // empty basket

        Assert.True(result.IsFailure);
        Assert.Empty(placed.GetMeasurementSnapshot());
        var span = Assert.Single(spans.Stopped, a => a.OperationName == "Checkout");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(OrderErrors.BasketEmpty.Code, span.GetTagItem(ShopTelemetry.Tags.ErrorCode));
    }

    [Fact]
    public async Task Checkout_adds_the_order_received_email_to_the_outbox_in_the_same_save()
    {
        BasketWith(1);

        await CreateService().PlaceOrderAsync(UserId, Address);

        var message = Assert.Single(_outbox.Items);
        Assert.Equal(_ana.Id, message.CustomerId);
        var payload = Messaging.OrderEventMessage.Deserialize(message.Payload);
        Assert.Equal(Messaging.OrderEventType.Placed, payload.Type);
        Assert.Equal("ana@test.local", payload.CustomerEmail);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Checkout_freezes_the_active_discount_into_the_order()
    {
        BasketWith(2);
        _discounts.Items.Add(Discount.Create("Spring", DiscountType.Percentage, 20, _lamp, null, DateTime.UtcNow.AddDays(-1), null));

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.True(result.IsSuccess);
        var line = Assert.Single(Assert.Single(_orders.Items).Lines);
        Assert.Equal(8m, line.UnitPrice.Value);
        Assert.Equal(10m, line.ListUnitPrice.Value);
        Assert.Equal("Spring", line.DiscountName);
        Assert.Equal(16m, _orders.Items[0].Total);
        Assert.Equal(4m, _orders.Items[0].DiscountTotal);
    }

    private Basket BasketWith(int quantity)
    {
        var basket = Basket.Create(_ana);
        basket.AddItem(_lamp, quantity);
        _baskets.Items.Add(basket);
        return basket;
    }

    [Fact]
    public async Task Checkout_takes_stock_places_the_order_and_empties_the_basket_in_one_save()
    {
        var basket = BasketWith(2);

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.True(result.IsSuccess);
        var order = Assert.Single(_orders.Items);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal("2026-001000", order.Number);
        Assert.Equal(3, _lamp.Stock.Value);
        Assert.True(basket.IsEmpty);
        Assert.Equal(1, _unitOfWork.SaveCount);
        // One committed transaction: the products stay locked from the load until the save.
        Assert.Equal((IsolationLevel.ReadCommitted, true), Assert.Single(_unitOfWork.Transactions));
    }

    [Fact]
    public async Task An_empty_basket_cannot_be_ordered()
    {
        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal(OrderErrors.BasketEmpty, result.Error);
    }

    [Fact]
    public async Task A_hidden_product_in_the_basket_blocks_checkout()
    {
        BasketWith(1);
        _lamp.Deactivate();

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal(OrderErrors.BasketHasProblems, result.Error);
        Assert.Empty(_orders.Items);
    }

    [Fact]
    public async Task Not_enough_stock_changes_nothing()
    {
        BasketWith(5);
        _lamp.SetStock(2);

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal("Basket.CannotPlace", result.Error.Code);
        Assert.Equal(2, _lamp.Stock.Value);
        Assert.Empty(_orders.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.False(Assert.Single(_unitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task A_concurrency_conflict_on_save_becomes_stock_changed()
    {
        // A product row changed without the lock (e.g. a basket line added in another tab after the lock was taken).
        BasketWith(1);
        _unitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal(OrderErrors.StockChanged, result.Error);
    }

    [Fact]
    public async Task A_customer_with_the_maximum_of_placed_orders_cannot_order_again()
    {
        for (var i = 0; i < Order.MaxPlacedOrdersPerCustomer; i++)
            ExistingOrderOfAna();
        BasketWith(1);

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal(OrderErrors.TooManyPlacedOrders, result.Error);
        Assert.Equal(5, _lamp.Stock.Value);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_customer_without_a_confirmed_email_cannot_order_and_nothing_changes()
    {
        _directory.UnconfirmedUserIds.Add(UserId);
        var basket = BasketWith(1);

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.Equal(OrderErrors.EmailNotConfirmed, result.Error);
        Assert.Equal(5, _lamp.Stock.Value);
        Assert.False(basket.IsEmpty);
        Assert.Empty(_orders.Items);
        Assert.Empty(_outbox.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Shipped_and_cancelled_orders_do_not_count_towards_the_limit()
    {
        for (var i = 0; i < Order.MaxPlacedOrdersPerCustomer - 1; i++)
            ExistingOrderOfAna();
        ExistingOrderOfAna().Ship();
        ExistingOrderOfAna().Cancel();
        BasketWith(1);

        var result = await CreateService().PlaceOrderAsync(UserId, Address);

        Assert.True(result.IsSuccess);
    }

    private Order ExistingOrderOfAna()
    {
        var soap = Product.Create("Soap", null, 3m, 10, Category.Create("Soaps", null));
        var order = Order.Place(
            $"2025-{_orders.Items.Count:D6}", _ana, DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "MK", "+389 70 000 000"),
            [(soap, 1, PriceQuote.Regular(3m))]);
        _orders.Items.Add(order);
        return order;
    }

    [Fact]
    public async Task An_invalid_address_is_rejected_before_anything_is_loaded()
    {
        BasketWith(1);

        var result = await CreateService().PlaceOrderAsync(UserId, Address with { Street = " " });

        TestValidation.AssertInvalid(result, nameof(CheckoutRequest.Street));
        Assert.Equal(5, _lamp.Stock.Value);
    }

    [Fact]
    public async Task Behind_the_validator_the_address_itself_refuses_a_blank_street()
    {
        BasketWith(1);

        var result = await CreateService(validate: false).PlaceOrderAsync(UserId, Address with { Street = " " });

        Assert.Equal("Address.FieldRequired", result.Error.Code);
        Assert.Equal(5, _lamp.Stock.Value);
    }

    // ---- Paid online ----

    private static readonly CheckoutRequest Online = Address with { PaymentMethod = PaymentMethod.Online };

    [Fact]
    public async Task An_online_order_takes_the_stock_and_says_nothing_until_it_is_paid()
    {
        using var placed = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.placed");
        var basket = BasketWith(2);

        var result = await CreateService().PlaceOrderAsync(UserId, Online);

        Assert.True(result.IsSuccess);
        var order = Assert.Single(_orders.Items);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentMethod.Online), (order.Status, order.PaymentMethod));
        Assert.Equal((_bank.Provider, 20m), (order.Payment!.Provider, order.Payment.Amount));
        Assert.Equal(3, _lamp.Stock.Value);
        Assert.True(basket.IsEmpty);
        Assert.Empty(_outbox.Items);
        Assert.Empty(placed.GetMeasurementSnapshot());
        // The bank is asked after the transaction: a slow one must not hold the products' locks.
        Assert.Equal(0, _bank.PurchaseCount);
    }

    [Theory]
    [InlineData(PaymentChannel.ProviderPage)]
    [InlineData(PaymentChannel.Card)]
    public async Task The_order_is_paid_where_the_customer_chose(PaymentChannel channel)
    {
        BasketWith(1);

        await CreateService().PlaceOrderAsync(UserId, Online with { PaymentChannel = channel });

        Assert.Equal(channel, Assert.Single(_orders.Items).Payment!.Channel);
    }

    [Fact]
    public async Task Without_a_bank_an_online_order_is_refused_and_nothing_changes()
    {
        _bank.IsEnabled = false;
        var basket = BasketWith(1);

        var result = await CreateService().PlaceOrderAsync(UserId, Online);

        Assert.Equal(PaymentErrors.NotAvailable, result.Error);
        Assert.False(basket.IsEmpty);
        Assert.Empty(_orders.Items);
    }

    [Fact]
    public async Task Orders_waiting_for_their_payment_count_towards_the_limit()
    {
        // They hold stock like the others; without the limit one account could block it all without paying.
        for (var i = 0; i < Order.MaxPlacedOrdersPerCustomer; i++)
        {
            BasketWith(1);
            Assert.True((await CreateService().PlaceOrderAsync(UserId, Online)).IsSuccess);
            _baskets.Items.Clear();
        }

        BasketWith(1);

        Assert.Equal(OrderErrors.TooManyPlacedOrders, (await CreateService().PlaceOrderAsync(UserId, Online)).Error);
    }
}
