using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Order;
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

public sealed class OrderAdminServiceTests : IDisposable
{
    private static readonly DateTime Today = new(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);

    private readonly FakeOrderRepository _orders = new();
    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeCustomerDirectory _directory = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly TestMeterFactory _meters = new();
    private readonly Customer _ana = Customer.Create("user-ana", "Ana");
    private readonly Product _lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));

    public OrderAdminServiceTests() => _directory.Contacts[_ana.Id] = new CustomerContact("ana@test.local", "Ana");

    public void Dispose() => _meters.Dispose();

    private OrderAdminService CreateService() =>
        new(_orders, new OrderEventRecorder(_outbox, _directory, TimeProvider.System),
            new PaymentRefunder(_orders, new FakePaymentGateway(), _unitOfWork, TimeProvider.System, _meters.Metrics, NullLogger<PaymentRefunder>.Instance),
            _unitOfWork, _meters.Metrics);

    private Order PlaceOrder(string recipient = "Ana", DateTime? placedAtUtc = null)
    {
        var order = Order.Place(
            $"2026-{_orders.Items.Count + 1:D6}", _ana,
            DeliveryAddress.Create(recipient, "Main 1", "Skopje", "1000", "MK", "+389 70 000 000"),
            [(_lamp, 1, PriceQuote.Regular(10m))]);
        _orders.Items.Add(order.CreatedAt(placedAtUtc ?? Today));
        return order;
    }

    private OrderEventType EmailSent() => OrderEventMessage.Deserialize(Assert.Single(_outbox.Items).Payload).Type;

    [Fact]
    public async Task Shipping_tells_the_customer_and_is_counted_as_an_admin_change()
    {
        using var changes = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.status_changes");
        var order = PlaceOrder();

        var result = await CreateService().ShipAsync(order.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Equal(OrderEventType.Shipped, EmailSent());
        Assert.Equal(1, _unitOfWork.SaveCount);
        var measurement = Assert.Single(changes.GetMeasurementSnapshot());
        Assert.Equal("shipped", measurement.Tags["status"]);
        Assert.Equal(OrderChangedBy.Admin, measurement.Tags["changed_by"]);
    }

    [Fact]
    public async Task Delivering_sends_no_email()
    {
        var order = PlaceOrder();
        order.Ship();

        var result = await CreateService().DeliverAsync(order.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Empty(_outbox.Items);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Cancelling_gives_the_stock_back_and_tells_the_customer()
    {
        var order = PlaceOrder();
        Assert.Equal(4, _lamp.Stock.Value);

        var result = await CreateService().CancelAsync(order.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(5, _lamp.Stock.Value);
        Assert.Equal(OrderEventType.Cancelled, EmailSent());
        // One committed transaction: the products stay locked from the load until the save.
        Assert.True(Assert.Single(_unitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task Shipping_needs_no_transaction_of_its_own()
    {
        // Only a change of the stock locks products; a status change is guarded by the order's row version alone.
        var order = PlaceOrder();

        await CreateService().ShipAsync(order.Id);

        Assert.Empty(_unitOfWork.Transactions);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_change_the_order_does_not_allow_saves_and_sends_nothing()
    {
        var order = PlaceOrder();

        var result = await CreateService().DeliverAsync(order.Id); // not shipped yet

        Assert.Equal(DomainErrorCodes.OrderInvalidTransition, result.Error.Code);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Empty(_outbox.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_unknown_order_is_not_found()
    {
        Assert.Equal(OrderErrors.NotFound, (await CreateService().ShipAsync(Guid.NewGuid())).Error);
        Assert.Equal(OrderErrors.NotFound, (await CreateService().GetAsync(Guid.NewGuid())).Error);
    }

    [Fact]
    public async Task A_change_that_fails_to_save_is_not_counted()
    {
        using var changes = new MetricCollector<long>(_meters, ShopTelemetry.Name, "shop.orders.status_changes");
        var order = PlaceOrder();
        _unitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        var result = await CreateService().ShipAsync(order.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Empty(changes.GetMeasurementSnapshot());
    }

    [Fact]
    public async Task The_list_filters_by_status()
    {
        PlaceOrder();
        var shipped = PlaceOrder();
        shipped.Ship();

        var page = await CreateService().GetPagedAsync(new OrderListRequest { Status = OrderStatus.Shipped });

        Assert.Equal(shipped.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task The_list_searches_the_number_and_the_recipients_name()
    {
        var byNumber = PlaceOrder();
        var byName = PlaceOrder(recipient: "Marija Petrova");
        PlaceOrder(recipient: "Bob");

        var number = await CreateService().GetPagedAsync(new OrderListRequest { Search = byNumber.Number });
        var name = await CreateService().GetPagedAsync(new OrderListRequest { Search = "Petrova" });

        Assert.Equal(byNumber.Id, Assert.Single(number.Items).Id);
        Assert.Equal(byName.Id, Assert.Single(name.Items).Id);
    }

    [Fact]
    public async Task The_date_range_includes_its_start_and_excludes_its_end()
    {
        PlaceOrder(placedAtUtc: Today.AddTicks(-1));
        var atStart = PlaceOrder(placedAtUtc: Today);
        var lastTick = PlaceOrder(placedAtUtc: Today.AddDays(1).AddTicks(-1));
        PlaceOrder(placedAtUtc: Today.AddDays(1));

        var page = await CreateService().GetPagedAsync(
            new OrderListRequest { PlacedFromUtc = Today, PlacedToUtc = Today.AddDays(1) });

        Assert.Equal([lastTick.Id, atStart.Id], page.Items.Select(o => o.Id));
    }

    [Fact]
    public async Task Only_placed_orders_wait_to_be_shipped()
    {
        PlaceOrder();
        PlaceOrder();
        PlaceOrder().Ship();
        PlaceOrder().Cancel();

        Assert.Equal(2, await CreateService().CountPlacedAsync());
    }
}
