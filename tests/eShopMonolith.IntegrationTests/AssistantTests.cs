using System.Net;
using System.Net.Http.Json;
using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Models.Assistant;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The assistant through the real endpoint, tools and database, with <see cref="FakeAssistantModel"/> as the model:
/// who may ask, which cards come back, the daily limit and what a failure leaves behind. Every test uses a customer and
/// messages of its own, because all tests share one app.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class AssistantTests(EShopWebApplicationFactory factory)
{
    private const int Limit = EShopWebApplicationFactory.AssistantDailyMessageLimit;

    private static async Task<AssistantAnswerModel> AnswerAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssistantAnswerModel>())!;
    }

    private static async Task<string> ErrorAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<AssistantErrorModel>())!.Message;

    [Fact]
    public async Task A_customer_gets_cards_built_from_the_database()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Pearl necklace");
        var productId = await factory.CreateProductAsync(categoryId, name, price: 85m, stock: 0);
        var customer = await factory.RegisterCustomerAsync();

        var answer = await AnswerAsync(await customer.Client.AskAssistantAsync(name));

        Assert.Equal(FakeAssistantModel.DefaultText, answer.Text);
        var card = Assert.Single(answer.Products);
        Assert.Equal(name, card.Name);
        Assert.Equal($"/Products/Details/{productId}", card.Url);
        Assert.Equal(85m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture), card.Price);
        Assert.False(card.IsInStock);
        Assert.Equal(Limit - 1, answer.RemainingToday);
    }

    [Fact]
    public async Task Ids_no_tool_returned_and_hidden_products_are_dropped()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var shown = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Candle"));
        var notReturned = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Magnet"));
        var hidden = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Box"), active: false);
        var message = CatalogTestData.Unique("candles and more");
        factory.Assistant.Script(message, async (tools, cancellationToken) =>
        {
            Assert.Null(await tools.GetProductAsync(hidden, cancellationToken));
            await tools.GetProductAsync(shown, cancellationToken);
            return new AssistantModelReply("Three things.", [hidden, Guid.NewGuid(), notReturned, shown], 100, 10);
        });
        var customer = await factory.RegisterCustomerAsync();

        var answer = await AnswerAsync(await customer.Client.AskAssistantAsync(message));

        Assert.Equal($"/Products/Details/{shown}", Assert.Single(answer.Products).Url);
    }

    [Fact]
    public async Task The_text_comes_back_as_plain_text_for_the_page_to_encode()
    {
        var message = CatalogTestData.Unique("markup");
        const string Markup = "<img src=x onerror=alert(1)> Try <b>this</b>";
        factory.Assistant.Script(message, (_, _) => Task.FromResult(new AssistantModelReply(Markup, [], 100, 10)));
        var customer = await factory.RegisterCustomerAsync();

        var answer = await AnswerAsync(await customer.Client.AskAssistantAsync(message));

        Assert.Equal(Markup, answer.Text);
    }

    [Fact]
    public async Task After_the_daily_limit_the_customer_is_refused_and_the_model_is_not_asked()
    {
        var customer = await factory.RegisterCustomerAsync();
        var prefix = CatalogTestData.Unique("limit");
        for (var i = 0; i < Limit; i++)
            await AnswerAsync(await customer.Client.AskAssistantAsync($"{prefix} {i}"));

        var refused = await customer.Client.AskAssistantAsync($"{prefix} over");

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Contains("today", await ErrorAsync(refused), StringComparison.Ordinal);
        Assert.DoesNotContain($"{prefix} over", factory.Assistant.Messages);

        // Another customer has a limit of their own.
        var other = await factory.RegisterCustomerAsync();
        await AnswerAsync(await other.Client.AskAssistantAsync($"{prefix} other"));
    }

    [Fact]
    public async Task A_failed_message_is_not_counted_and_its_text_is_not_logged()
    {
        var secret = CatalogTestData.Unique("my secret gift idea");
        factory.Assistant.Script(secret, (_, _) => throw new HttpRequestException("The model is unreachable."));
        var customer = await factory.RegisterCustomerAsync();

        var failed = await customer.Client.AskAssistantAsync(secret);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Contains("search", await ErrorAsync(failed), StringComparison.Ordinal);
        var next = await AnswerAsync(await customer.Client.AskAssistantAsync(CatalogTestData.Unique("anything")));
        Assert.Equal(Limit - 1, next.RemainingToday);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Messages_sent_at_once_do_not_pass_the_daily_limit()
    {
        const int Extra = 3;
        var customer = await factory.RegisterCustomerAsync();
        var prefix = CatalogTestData.Unique("at once");
        var asked = 0;
        var refused = 0;
        // The model answers only when the extra messages were refused – or when one too many has reached it.
        var decided = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var messages = Enumerable.Range(0, Limit + Extra).Select(i => $"{prefix} {i}").ToList();
        foreach (var message in messages)
        {
            factory.Assistant.Script(message, async (_, cancellationToken) =>
            {
                if (Interlocked.Increment(ref asked) > Limit)
                    decided.TrySetResult();
                await decided.Task.WaitAsync(cancellationToken);
                return new AssistantModelReply("Hello.", [], 100, 10);
            });
        }

        async Task<HttpStatusCode> SendAsync(string message)
        {
            using var response = await customer.Client.AskAssistantAsync(message);
            if (response.StatusCode == HttpStatusCode.TooManyRequests && Interlocked.Increment(ref refused) == Extra)
                decided.TrySetResult();
            return response.StatusCode;
        }

        var statuses = await Task.WhenAll(messages.Select(SendAsync));

        Assert.Equal(Limit, asked);
        Assert.Equal(Limit, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(Extra, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task A_failed_message_gives_back_only_its_own_count()
    {
        var customer = await factory.RegisterCustomerAsync();
        var failing = CatalogTestData.Unique("failing");
        var isAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mayFail = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Assistant.Script(failing, async (_, cancellationToken) =>
        {
            isAsked.SetResult();
            await mayFail.Task.WaitAsync(cancellationToken);
            throw new HttpRequestException("The model is unreachable.");
        });

        // Another message is answered while the first still waits for the model; then the first fails.
        var first = customer.Client.AskAssistantAsync(failing);
        await isAsked.Task;
        var second = await AnswerAsync(await customer.Client.AskAssistantAsync(CatalogTestData.Unique("second")));
        mayFail.SetResult();
        var failed = await first;
        var third = await AnswerAsync(await customer.Client.AskAssistantAsync(CatalogTestData.Unique("third")));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal(Limit - 2, second.RemainingToday);
        Assert.Equal(Limit - 2, third.RemainingToday);
    }

    [Fact]
    public async Task A_customer_with_an_unconfirmed_email_is_refused()
    {
        var customer = await factory.RegisterCustomerAsync(confirmEmail: false);
        var message = CatalogTestData.Unique("unconfirmed");

        var response = await customer.Client.AskAssistantAsync(message);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("confirm", await ErrorAsync(response), StringComparison.Ordinal);
        Assert.DoesNotContain(message, factory.Assistant.Messages);
    }

    [Fact]
    public async Task A_visitor_and_the_admin_cannot_ask()
    {
        var visitor = factory.CreateClientWithoutRedirects();
        var admin = await factory.CreateAdminClientAsync();

        var asVisitor = await visitor.AskAssistantAsync("hello", withToken: false);
        var asAdmin = await admin.AskAssistantAsync("hello", withToken: false);

        Assert.StartsWith("/Account/Login", asVisitor.Headers.Location!.PathAndQuery);
        Assert.StartsWith("/Account/AccessDenied", asAdmin.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task A_message_without_the_anti_forgery_token_is_refused()
    {
        var customer = await factory.RegisterCustomerAsync();
        var message = CatalogTestData.Unique("no token");

        var response = await customer.Client.AskAssistantAsync(message, withToken: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(message, factory.Assistant.Messages);
    }

    [Fact]
    public async Task A_too_long_message_is_refused_with_the_reason()
    {
        var customer = await factory.RegisterCustomerAsync();

        var response = await customer.Client.AskAssistantAsync(new string('a', 501));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("500", await ErrorAsync(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_a_customer_sees_the_panel()
    {
        var customer = await factory.RegisterCustomerAsync();
        var admin = await factory.CreateAdminClientAsync();
        var visitor = factory.CreateClientWithoutRedirects();

        Assert.Contains("id=\"assistant\"", await customer.Client.GetStringAsync("/"), StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"assistant\"", await admin.GetStringAsync("/"), StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"assistant\"", await visitor.GetStringAsync("/"), StringComparison.Ordinal);
    }
}
