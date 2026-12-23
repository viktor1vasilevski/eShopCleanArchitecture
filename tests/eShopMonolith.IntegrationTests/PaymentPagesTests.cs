using System.Net;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.IntegrationTests;

/// <summary>Paying online as the customer and the admin see it. The rules behind it: <see cref="PaymentFlowTests"/>.</summary>
[Collection(WebAppCollection.Name)]
public sealed class PaymentPagesTests(EShopWebApplicationFactory factory)
{
    private const string PayNow = "Pay with Bank";

    private async Task<TestCustomer> CustomerWithBasketAsync()
    {
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 30m, stock: 5), quantity: 2);
        return customer;
    }

    private async Task<(TestCustomer Customer, Order Order, FakePurchase AtBank)> SentToBankAsync()
    {
        var customer = await CustomerWithBasketAsync();
        var response = await customer.CheckoutAsync(PaymentMethod.Online);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var purchase = factory.Bank.FindPurchase(response.Headers.Location!.Segments[^1])!;
        return (customer, await OrderOfAsync(customer), purchase);
    }

    private async Task<(TestCustomer Customer, Order Order, FakePurchase AtBank)> PaidAsync()
    {
        var (customer, order, purchase) = await SentToBankAsync();
        purchase.Approve();
        await customer.Client.GetAsync(purchase.Links.Approved);
        return (customer, await OrderOfAsync(customer), purchase);
    }

    private Task<Order> OrderOfAsync(TestCustomer customer) => factory.WithServiceAsync<AppDbContext, Order>(async db =>
    {
        var userId = await db.Users.Where(u => u.Email == customer.Email).Select(u => u.Id).SingleAsync();
        return await db.Set<Order>().AsNoTracking().Include(o => o.Payment).SingleAsync(o => o.Customer!.UserId == userId);
    });

    private static async Task<string> PageAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static string PathOf(Order order) => $"/Orders/Details/{order.Id}";

    private static async Task<string> PolicyOfAsync(HttpClient client, string path) =>
        string.Join(", ", (await client.GetAsync(path)).Headers.GetValues("Content-Security-Policy"));

    // ---- Checkout ----

    [Fact]
    public async Task Paying_online_leads_from_checkout_to_the_bank()
    {
        var customer = await CustomerWithBasketAsync();
        Assert.Contains(PayNow, await PageAsync(customer.Client, "/Checkout"), StringComparison.Ordinal);

        var response = await customer.CheckoutAsync(PaymentMethod.Online);

        Assert.Equal("bank.test", response.Headers.Location!.Host);
        var order = await OrderOfAsync(customer);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentMethod.Online), (order.Status, order.PaymentMethod));
        var links = factory.Bank.PurchaseOf(order.Payment!.Id).Links;
        Assert.Equal($"https://localhost/Payments/Approved/{order.Id}", links.Approved.AbsoluteUri);
        Assert.Equal($"https://localhost/Payments/Cancelled/{order.Id}", links.Cancelled.AbsoluteUri);
    }

    [Fact]
    public async Task Without_a_provider_only_payment_on_delivery_is_offered()
    {
        var customer = await CustomerWithBasketAsync();
        factory.Bank.IsEnabled = false;
        try
        {
            var page = await PageAsync(customer.Client, "/Checkout");
            Assert.DoesNotContain("Pay with", page, StringComparison.Ordinal);
            Assert.Contains("on delivery", page, StringComparison.Ordinal);

            // Somebody sends the choice anyway.
            var forced = await customer.CheckoutAsync(PaymentMethod.Online);
            Assert.Equal(HttpStatusCode.OK, forced.StatusCode);
            Assert.Contains(PaymentErrors.NotAvailable.Message, await forced.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            factory.Bank.IsEnabled = true;
        }

        Assert.Equal(HttpStatusCode.Redirect, (await customer.CheckoutAsync()).StatusCode);
        Assert.Equal(OrderStatus.Placed, (await OrderOfAsync(customer)).Status);
    }

    [Fact]
    public async Task When_the_bank_is_down_the_order_waits_and_can_be_paid_later()
    {
        var customer = await CustomerWithBasketAsync();
        factory.Bank.StartError = PaymentErrors.ProviderUnavailable;
        Order order;
        try
        {
            var response = await customer.CheckoutAsync(PaymentMethod.Online);
            order = await OrderOfAsync(customer);
            Assert.Equal(PathOf(order), response.Headers.Location!.OriginalString);
            var page = await PageAsync(customer.Client, PathOf(order));
            Assert.Contains(PaymentErrors.ProviderUnavailable.Message, page, StringComparison.Ordinal);
            Assert.Contains(PayNow, page, StringComparison.Ordinal);
        }
        finally
        {
            factory.Bank.StartError = null;
        }

        var paying = await PayAsync(customer, order);

        Assert.Equal("bank.test", paying.Headers.Location!.Host);
    }

    private static Task<HttpResponseMessage> PayAsync(TestCustomer customer, Order order) =>
        customer.Client.SubmitFormAsync("/Profile", $"/Payments/Pay/{order.Id}", new Dictionary<string, string>());

    // ---- The browser may go to the bank, from these pages only ----

    [Fact]
    public async Task Only_pages_that_lead_to_the_bank_allow_it_as_a_form_target()
    {
        var customer = await CustomerWithBasketAsync();
        var toBank = SecurityHeaders.ContentSecurityPolicy.Replace(
            "form-action 'self';", "form-action 'self' https://bank.test;", StringComparison.Ordinal);
        Assert.Equal(toBank, await PolicyOfAsync(customer.Client, "/Checkout"));

        var purchase = factory.Bank.FindPurchase((await customer.CheckoutAsync(PaymentMethod.Online)).Headers.Location!.Segments[^1])!;
        var path = PathOf(await OrderOfAsync(customer));
        Assert.Equal(toBank, await PolicyOfAsync(customer.Client, path));

        purchase.Approve();
        await customer.Client.GetAsync(purchase.Links.Approved);
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, await PolicyOfAsync(customer.Client, path));
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, await PolicyOfAsync(customer.Client, "/Orders"));
    }

    // ---- Coming back ----

    [Fact]
    public async Task Coming_back_after_approving_pays_the_order()
    {
        var (customer, order, purchase) = await SentToBankAsync();
        purchase.Approve();

        var back = await customer.Client.GetAsync($"{purchase.Links.Approved}?token=X&PayerID=Y");

        // A clean address: opening it again asks the bank nothing.
        Assert.Equal(PathOf(order), back.Headers.Location!.OriginalString);
        var page = await PageAsync(customer.Client, PathOf(order));
        Assert.Contains("Your payment arrived", page, StringComparison.Ordinal);
        Assert.Contains("Paid with Bank", page, StringComparison.Ordinal);
        Assert.DoesNotContain(PayNow, page, StringComparison.Ordinal);
        Assert.Equal(1, purchase.Captures);
    }

    [Fact]
    public async Task The_address_alone_proves_nothing()
    {
        var (customer, order, purchase) = await SentToBankAsync();

        await customer.Client.GetAsync(purchase.Links.Approved);

        var page = await PageAsync(customer.Client, PathOf(order));
        Assert.Contains(PaymentErrors.NotPaid.Message, page, StringComparison.Ordinal);
        Assert.Contains(PayNow, page, StringComparison.Ordinal);
        Assert.Equal(OrderStatus.AwaitingPayment, (await OrderOfAsync(customer)).Status);
    }

    [Fact]
    public async Task Turning_back_at_the_bank_leaves_the_choice_to_pay_or_cancel()
    {
        var (customer, order, purchase) = await SentToBankAsync();

        var back = await customer.Client.GetAsync(purchase.Links.Cancelled);

        Assert.Equal(PathOf(order), back.Headers.Location!.OriginalString);
        var page = await PageAsync(customer.Client, PathOf(order));
        Assert.Contains(PaymentErrors.NotPaid.Message, page, StringComparison.Ordinal);
        Assert.Contains(PayNow, page, StringComparison.Ordinal);
        Assert.Contains("Cancel order", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_old_link_does_not_say_that_a_paid_order_was_not_charged()
    {
        var (customer, order, purchase) = await PaidAsync();
        await PageAsync(customer.Client, PathOf(order)); // shows the thank-you message, once

        await customer.Client.GetAsync(purchase.Links.Cancelled);

        Assert.DoesNotContain("nothing was charged", await PageAsync(customer.Client, PathOf(order)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pay_now_takes_an_approved_payment_instead_of_asking_again()
    {
        // The customer approved, closed the browser, and came back to the shop another way.
        var (customer, order, purchase) = await SentToBankAsync();
        purchase.Approve();

        var response = await PayAsync(customer, order);

        Assert.Equal(PathOf(order), response.Headers.Location!.OriginalString);
        Assert.Equal(OrderStatus.Placed, (await OrderOfAsync(customer)).Status);
        Assert.Equal(1, purchase.Captures);
    }

    [Fact]
    public async Task A_payment_the_bank_still_checks_is_not_offered_for_paying_again()
    {
        var (customer, order, purchase) = await SentToBankAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Pending;
        purchase.Approve();
        await customer.Client.GetAsync(purchase.Links.Approved);
        Assert.Contains(PaymentErrors.Pending.Message, await PageAsync(customer.Client, PathOf(order)), StringComparison.Ordinal);

        var again = await PayAsync(customer, order);

        Assert.Equal(PathOf(order), again.Headers.Location!.OriginalString);
        Assert.Contains(PaymentErrors.Pending.Message, await PageAsync(customer.Client, PathOf(order)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Somebody_elses_payment_does_not_exist()
    {
        var (_, order, purchase) = await SentToBankAsync();
        purchase.Approve();
        var stranger = await factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync(purchase.Links.Approved)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync(purchase.Links.Cancelled)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PayAsync(stranger, order)).StatusCode);
        Assert.Equal(0, purchase.Captures);
    }

    // ---- The admin ----

    [Fact]
    public async Task The_admin_sees_who_has_not_paid_and_can_only_cancel_it()
    {
        var (_, order, _) = await SentToBankAsync();
        using var admin = await factory.CreateAdminClientAsync();

        Assert.Contains(order.Number, await PageAsync(admin, $"/Admin/Orders?status=AwaitingPayment&search={order.Number}"), StringComparison.Ordinal);
        Assert.DoesNotContain(PathOf(order), await PageAsync(admin, $"/Admin/Orders?status=Placed&search={order.Number}"), StringComparison.Ordinal);
        var page = await PageAsync(admin, $"/Admin{PathOf(order)}");
        Assert.Contains("Not paid yet", page, StringComparison.Ordinal);
        Assert.Contains("Cancel order", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Mark as shipped", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelling_a_paid_order_shows_the_refund_to_both()
    {
        var (customer, order, purchase) = await PaidAsync();
        using var admin = await factory.CreateAdminClientAsync();
        var paid = await PageAsync(admin, $"/Admin{PathOf(order)}");
        Assert.Contains("Paid with Bank", paid, StringComparison.Ordinal);
        Assert.Contains(purchase.CaptureReference!, paid, StringComparison.Ordinal);

        await admin.SubmitFormAsync($"/Admin{PathOf(order)}", $"/Admin/Orders/Cancel/{order.Id}", new Dictionary<string, string>());

        Assert.Equal(60m, purchase.Refunded);
        Assert.Contains("Refunded", await PageAsync(admin, $"/Admin{PathOf(order)}"), StringComparison.Ordinal);
        Assert.Contains("Refunded", await PageAsync(customer.Client, PathOf(order)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_refund_tells_the_admin_what_to_do()
    {
        var (customer, order, purchase) = await PaidAsync();
        purchase.RefundAnswer = RefundOutcome.Refused;
        await customer.Client.SubmitFormAsync(PathOf(order), $"/Orders/Cancel/{order.Id}", new Dictionary<string, string>());
        using var admin = await factory.CreateAdminClientAsync();

        Assert.Contains("Send the money back by hand", await PageAsync(admin, $"/Admin{PathOf(order)}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_wrong_amount_tells_the_admin_what_to_do_and_the_customer_not_to_pay_again()
    {
        var (customer, order, purchase) = await SentToBankAsync();
        purchase.Amount = 1m;
        purchase.Approve();
        await customer.Client.GetAsync(purchase.Links.Approved);
        using var admin = await factory.CreateAdminClientAsync();

        var customerPage = await PageAsync(customer.Client, PathOf(order));
        Assert.Contains(PaymentErrors.AmountMismatch.Message, customerPage, StringComparison.Ordinal);
        Assert.DoesNotContain(PayNow, customerPage, StringComparison.Ordinal);
        // The bank's "back to the shop" link must not say that nothing was charged.
        await customer.Client.GetAsync(purchase.Links.Cancelled);
        Assert.DoesNotContain("nothing was charged", await PageAsync(customer.Client, PathOf(order)), StringComparison.Ordinal);

        var adminPage = await PageAsync(admin, $"/Admin{PathOf(order)}");
        Assert.Contains("took another amount", adminPage, StringComparison.Ordinal);
        Assert.Contains(purchase.CaptureReference!, adminPage, StringComparison.Ordinal);
        Assert.DoesNotContain("cancelled by itself", adminPage, StringComparison.Ordinal);

        await admin.SubmitFormAsync($"/Admin{PathOf(order)}", $"/Admin/Orders/Cancel/{order.Id}", new Dictionary<string, string>());

        Assert.Equal(OrderStatus.Cancelled, (await OrderOfAsync(customer)).Status);
        Assert.Equal(0m, purchase.Refunded);
        Assert.Contains("took another amount", await PageAsync(admin, $"/Admin{PathOf(order)}"), StringComparison.Ordinal);
    }

    // ---- What leaves the shop ----

    [Fact]
    public async Task The_link_that_pays_is_on_no_page_and_in_no_answer()
    {
        var (customer, order, purchase) = await SentToBankAsync();
        using var admin = await factory.CreateAdminClientAsync();

        Assert.DoesNotContain(purchase.Reference, await PageAsync(customer.Client, PathOf(order)), StringComparison.Ordinal);
        Assert.DoesNotContain(purchase.Reference, await PageAsync(admin, $"/Admin{PathOf(order)}"), StringComparison.Ordinal);
        // The MCP tool GetOrder returns this object as it is.
        var answer = await factory.WithServiceAsync<IOrderAdminService, string>(async s =>
            System.Text.Json.JsonSerializer.Serialize((await s.GetAsync(order.Id)).Value));
        Assert.Contains("\"Provider\":\"Bank\"", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(purchase.Reference, answer, StringComparison.Ordinal);
    }
}
