using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Settings;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>A shop with one customer, one product (5 in stock) and a bank, for the tests of online payments.</summary>
internal sealed class PaymentTestShop : IDisposable
{
    public const string UserId = "user-ana";
    public const int InitialStock = 5;
    public static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    public static readonly PaymentReturnLinks Links = new(new Uri("https://shop.test/return"), new Uri("https://shop.test/cancel"));

    private readonly FakeLogCollector _log = new();

    public PaymentTestShop() => Directory.Contacts[Ana.Id] = new CustomerContact("ana@test.local", "Ana");

    public FakeOrderRepository Orders { get; } = new();
    public FakeOutboxRepository Outbox { get; } = new();
    public FakeCustomerDirectory Directory { get; } = new();
    public FakeUnitOfWork UnitOfWork { get; } = new();
    public FakePaymentGateway Bank { get; } = new();
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(Now));
    public TestMeterFactory Meters { get; } = new();
    public Customer Ana { get; } = Customer.Create(UserId, "Ana");
    public Product Icon { get; } = Product.Create("Icon", null, 30m, InitialStock, Category.Create("Icons", null));

    public PaymentRefunder Refunder => new(Orders, Bank, UnitOfWork, Clock, Meters.Metrics, Logger<PaymentRefunder>());

    public PaymentService Payments => new(Orders, Bank, Collector, UnitOfWork);

    public PaymentProcessor Processor =>
        new(Orders, Bank, Collector, Refunder, Events, UnitOfWork, new PaymentSettings(TimeSpan.FromHours(1)), Clock,
            Meters.Metrics, Logger<PaymentProcessor>());

    public FakePaymentNotificationReader Reader { get; } = new();

    public PaymentNotificationService Notifications => new(Reader, Orders, Bank, Collector, Logger<PaymentNotificationService>());

    public OrderEventRecorder Events => new(Outbox, Directory, Clock);

    private PaymentCollector Collector => new(Orders, Bank, Refunder, Events, UnitOfWork, Clock, Meters.Metrics, Logger<PaymentCollector>());

    public IReadOnlyList<OrderEventType> Emails => [.. Outbox.Items.Select(m => OrderEventMessage.Deserialize(m.Payload).Type)];

    public IEnumerable<FakeLogRecord> LoggedErrors => _log.GetSnapshot().Where(r => r.Level == LogLevel.Error);

    public IEnumerable<FakeLogRecord> LoggedWarnings => _log.GetSnapshot().Where(r => r.Level == LogLevel.Warning);

    /// <summary>An order of 2 icons (60.00) that waits for its payment.</summary>
    public Order PlaceOnline(
        DateTime? placedAtUtc = null, string? provider = null, PaymentChannel channel = PaymentChannel.ProviderPage)
    {
        var order = Order.PlaceForOnlinePayment(
            $"2026-{Orders.Items.Count:D6}", Ana, Address(), [(Icon, 2, PriceQuote.Regular(30m))], provider ?? Bank.Provider, channel);
        order.CreatedAt(placedAtUtc ?? Now);
        order.Payment!.CreatedAt(placedAtUtc ?? Now);
        Orders.Items.Add(order);
        return order;
    }

    /// <summary>The customer has been sent to the bank.</summary>
    public async Task<(Order Order, FakePurchase Purchase)> StartAsync(DateTime? placedAtUtc = null)
    {
        var order = PlaceOnline(placedAtUtc);
        Assert.True((await Payments.StartAsync(UserId, order.Id, Links)).IsSuccess);
        return (order, Bank.PurchaseOf(order.Payment!.Id));
    }

    /// <summary>The customer sees the card fields.</summary>
    public async Task<(Order Order, FakePurchase Purchase)> StartCardAsync(DateTime? placedAtUtc = null)
    {
        var order = PlaceOnline(placedAtUtc, channel: PaymentChannel.Card);
        Assert.True((await Payments.StartCardAsync(UserId, order.Id, Links)).IsSuccess);
        return (order, Bank.PurchaseOf(order.Payment!.Id));
    }

    public async Task<(Order Order, FakePurchase Purchase)> PayAsync()
    {
        var (order, purchase) = await StartAsync();
        purchase.Approve();
        Assert.True((await Payments.ConfirmAsync(UserId, order.Id)).IsSuccess);
        return (order, purchase);
    }

    public static DeliveryAddress Address() =>
        DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000");

    public static (OrderStatus, PaymentStatus) StateOf(Order order) => (order.Status, order.Payment!.Status);

    public void Dispose() => Meters.Dispose();

    private FakeLogger<T> Logger<T>() => new(_log);
}
