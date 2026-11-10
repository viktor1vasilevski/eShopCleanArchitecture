using System.Net;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The real exception handling (GlobalExceptionHandler + /Home/Error) through test-only endpoints that throw
/// (<see cref="ThrowingTestController"/>). Each test uses a unique marker to find its own log entries.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class ExceptionHandlingTests(EShopWebApplicationFactory factory)
{
    private const string HandlerCategory = "eShopMonolith.Web.ErrorHandling.GlobalExceptionHandler";

    [Fact]
    public async Task Unexpected_exception_shows_500_page_with_trace_id_but_no_internals()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var marker = NewMarker();

        var response = await client.GetAsync($"/__test/throw/unexpected/{marker}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("Something went wrong", html);
        Assert.Contains("Trace ID:", html);
        Assert.DoesNotContain("Secret internals", html);
    }

    [Fact]
    public async Task Unexpected_exception_is_logged_once_as_error()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var marker = NewMarker();

        await client.GetAsync($"/__test/throw/unexpected/{marker}");

        // Exactly one entry carries the exception: ours. The middleware's own entry is suppressed.
        var entry = Assert.Single(EntriesWithException(marker));
        Assert.Equal(HandlerCategory, entry.Category);
        Assert.Equal(LogLevel.Error, entry.Level);
        // The path that failed – not /Home/Error, where the middleware has already pointed the request.
        Assert.Contains($"GET /__test/throw/unexpected/{marker}", entry.Message);
    }

    [Fact]
    public async Task Failed_post_is_rendered_on_the_error_page_too()
    {
        // The failed request is re-executed on /Home/Error with its original method; a POST must not trip anti-forgery.
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.PostAsync($"/__test/throw/unexpected/{NewMarker()}", content: null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("Something went wrong", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Escaped_domain_exception_shows_400_with_its_message_and_logs_a_warning()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var marker = NewMarker();

        var response = await client.GetAsync($"/__test/throw/domain/{marker}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(ThrowingTestController.DomainErrorMessage, await response.Content.ReadAsStringAsync());

        var entry = Assert.Single(factory.Logs.Entries, e => e.Message.Contains($"/__test/throw/domain/{marker}", StringComparison.Ordinal));
        Assert.Equal(HandlerCategory, entry.Category);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(ThrowingTestController.DomainErrorCode, entry.Message);
    }

    [Fact]
    public async Task Request_cancelled_by_the_client_is_handled_by_the_framework_not_logged_as_an_error()
    {
        // Documents framework behaviour we rely on (instead of re-implementing it): since .NET 8 the exception handler
        // middleware answers an aborted request itself (499, Debug log) and never calls GlobalExceptionHandler.
        using var client = factory.CreateClientWithoutRedirects();
        var marker = NewMarker();
        var abortedBefore = AbortedEntries().Count();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetAsync($"/__test/throw/slow/{marker}", cancellation.Token));

        // The server notices the cancellation a moment after the client: wait for the entry (with a timeout).
        await WaitUntilAsync(() => AbortedEntries().Count() > abortedBefore);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Category == HandlerCategory && e.Message.Contains(marker, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Level >= LogLevel.Warning && e.Message.Contains(marker, StringComparison.Ordinal));
    }

    private static string NewMarker() => Guid.NewGuid().ToString("N");

    private IEnumerable<CapturedLog> EntriesWithException(string marker) =>
        factory.Logs.Entries.Where(e => e.Exception?.Message.Contains(marker, StringComparison.Ordinal) == true);

    private IEnumerable<CapturedLog> AbortedEntries() =>
        factory.Logs.Entries.Where(e =>
            e.Category == "Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware"
            && e.Level == LogLevel.Debug
            && e.Message.Contains("aborted", StringComparison.OrdinalIgnoreCase));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The expected log entry did not appear within 10 seconds.");

            await Task.Delay(50);
        }
    }
}
