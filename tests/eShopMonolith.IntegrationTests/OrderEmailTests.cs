using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.IntegrationTests.Infrastructure;

namespace eShopMonolith.IntegrationTests;

/// <summary>Order change → outbox row (same commit) → background service → e-mail.</summary>
[Collection(WebAppCollection.Name)]
public sealed class OrderEmailTests(EShopWebApplicationFactory factory)
{
    private async Task<(TestCustomer Customer, Guid OrderId, string Number)> PlaceOrderAsync()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 25m);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);
        var checkout = await customer.CheckoutAsync();
        var orderId = Guid.Parse(checkout.Headers.Location!.OriginalString["/Orders/Details/".Length..]);
        var order = await factory.WithServiceAsync<IOrderAdminService, OrderDetailsResponse>(async s => (await s.GetAsync(orderId)).Value);
        return (customer, orderId, order.Number);
    }

    [Fact]
    public async Task Placing_an_order_sends_the_order_received_email()
    {
        var (customer, _, number) = await PlaceOrderAsync();

        var email = await factory.Emails.WaitForAsync($"We received your order {number}");

        Assert.Equal(customer.Email, email.To);
        Assert.Contains("$50.00", email.Body);
        Assert.Contains(customer.DisplayName, email.Body);
    }

    [Fact]
    public async Task The_order_and_its_outbox_message_are_saved_together()
    {
        var (_, orderId, _) = await PlaceOrderAsync();

        var payloads = await factory.WithServiceAsync<IRepository<OutboxMessage>, IReadOnlyList<string>>(r =>
            r.GetAsync(m => m.Payload, filter: m => m.Type == OrderEventMessage.MessageType));

        Assert.Contains(payloads, p => OrderEventMessage.Deserialize(p).OrderId == orderId);
    }

    [Fact]
    public async Task Shipping_and_cancelling_send_their_emails_and_delivering_does_not()
    {
        var (_, shippedId, shipped) = await PlaceOrderAsync();
        var (_, cancelledId, cancelled) = await PlaceOrderAsync();

        await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.ShipAsync(shippedId));
        await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.DeliverAsync(shippedId));
        await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.CancelAsync(cancelledId));

        await factory.Emails.WaitForAsync($"Your order {shipped} is on its way");
        await factory.Emails.WaitForAsync($"Your order {cancelled} was cancelled");
        Assert.Equal(2, factory.Emails.Sent.Count(e => e.Subject.Contains(shipped)));
    }
}
