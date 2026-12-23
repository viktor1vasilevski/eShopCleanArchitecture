using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.TestSupport;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class OrderServiceTests : IDisposable
{
    private const string UserId = "user-ana";

    private readonly FakeOrderRepository _orders = new();
    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeCustomerDirectory _directory = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly TestMeterFactory _meters = new();
    private readonly Customer _ana = Customer.Create(UserId, "Ana");
    private readonly Customer _bob = Customer.Create("user-bob", "Bob");
    private readonly Product _lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));

    public OrderServiceTests() => _directory.Contacts[_ana.Id] = new CustomerContact("ana@test.local", "Ana");

    public void Dispose() => _meters.Dispose();

    private OrderService CreateService() =>
        new(_orders, new OrderEventRecorder(_outbox, _directory, TimeProvider.System),
            new PaymentRefunder(_orders, new FakePaymentGateway(), _unitOfWork, TimeProvider.System, _meters.Metrics, NullLogger<PaymentRefunder>.Instance),
            _unitOfWork, _meters.Metrics);

    private Order PlaceOrder(Customer customer, int quantity = 2)
    {
        var order = Order.Place(
            $"2026-{_orders.Items.Count:D6}", customer,
            DeliveryAddress.Create(customer.DisplayName.Value, "Main 1", "Skopje", "1000", "MK", "+389 70 000 000"),
            [(_lamp, quantity, PriceQuote.Regular(10m))]);
        _orders.Items.Add(order);
        return order;
    }

    [Fact]
    public async Task Cancelling_gives_the_stock_back_and_adds_the_email_in_one_save()
    {
        var order = PlaceOrder(_ana);
        Assert.Equal(3, _lamp.Stock.Value);

        var result = await CreateService().CancelAsync(UserId, order.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(5, _lamp.Stock.Value);
        var payload = OrderEventMessage.Deserialize(Assert.Single(_outbox.Items).Payload);
        Assert.Equal(OrderEventType.Cancelled, payload.Type);
        Assert.Equal(1, _unitOfWork.SaveCount);
        // One committed transaction: the products stay locked from the load until the save.
        Assert.True(Assert.Single(_unitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task A_cancellation_by_the_customer_is_counted_once_it_is_saved()
    {
        using var changes = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.status_changes");
        var order = PlaceOrder(_ana);

        await CreateService().CancelAsync(UserId, order.Id);

        var measurement = Assert.Single(changes.GetMeasurementSnapshot());
        Assert.Equal("cancelled", measurement.Tags["status"]);
        Assert.Equal(OrderChangedBy.Customer, measurement.Tags["changed_by"]);
    }

    [Fact]
    public async Task A_cancellation_that_fails_to_save_is_not_counted()
    {
        using var changes = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.status_changes");
        var order = PlaceOrder(_ana);
        _unitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        var result = await CreateService().CancelAsync(UserId, order.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Empty(changes.GetMeasurementSnapshot());
    }

    [Fact]
    public async Task Someone_elses_order_is_not_found_and_stays_as_it_is()
    {
        var order = PlaceOrder(_bob);

        var result = await CreateService().CancelAsync(UserId, order.Id);

        Assert.Equal(OrderErrors.NotFound, result.Error);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_shipped_order_cannot_be_cancelled()
    {
        var order = PlaceOrder(_ana);
        order.Ship();

        var result = await CreateService().CancelAsync(UserId, order.Id);

        Assert.Equal(DomainErrorCodes.OrderInvalidTransition, result.Error.Code);
        Assert.Equal(3, _lamp.Stock.Value);
        Assert.Empty(_outbox.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_customer_sees_only_their_own_orders()
    {
        var mine = PlaceOrder(_ana);
        PlaceOrder(_bob);

        var page = await CreateService().GetMyOrdersAsync(UserId, page: 1);

        Assert.Equal(mine.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task A_customer_cannot_open_someone_elses_order()
    {
        var mine = PlaceOrder(_ana);
        var bobs = PlaceOrder(_bob);

        var own = await CreateService().GetMyOrderAsync(UserId, mine.Id);
        var other = await CreateService().GetMyOrderAsync(UserId, bobs.Id);

        Assert.True(own.IsSuccess);
        Assert.Equal(2, Assert.Single(own.Value.Lines).Quantity);
        Assert.Equal(OrderErrors.NotFound, other.Error);
    }
}
