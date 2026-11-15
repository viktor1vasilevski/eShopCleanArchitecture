using System.Net;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Phase 19: with <c>Health:ReadyKey</c> set (in Azure, by the pipeline for every deployment), only a caller with the key
/// gets an answer from <c>/health/ready</c>. Everybody else gets a bare 404, and the database is not touched – an open
/// probe would let anyone keep the serverless database awake.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class ReadinessKeyTests(EShopWebApplicationFactory factory)
{
    private readonly string _key = Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Only_a_caller_with_the_key_reaches_the_checks_and_nobody_else_touches_the_database()
    {
        await using var app = WithKey();
        using var client = app.CreateClient();
        var activity = app.Services.GetRequiredService<DatabaseActivity>();

        var withoutKey = await client.GetAsync("/health/ready");
        var wrongKey = await client.SendAsync(Ready(_key + "x"));

        foreach (var refused in new[] { withoutKey, wrongKey })
        {
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
            Assert.Empty(await refused.Content.ReadAsStringAsync()); // a bare 404, not the HTML status page
        }

        Assert.Null(activity.LastUsedUtc);

        var withKey = await client.SendAsync(Ready(_key));

        Assert.Equal(HttpStatusCode.OK, withKey.StatusCode);
        Assert.Equal("Healthy", await withKey.Content.ReadAsStringAsync());
        Assert.NotNull(activity.LastUsedUtc); // the checks ran: they opened a connection
    }

    [Fact]
    public async Task Liveness_stays_open_when_a_key_is_configured()
    {
        await using var app = WithKey();
        using var client = app.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> WithKey() =>
        factory.WithWebHostBuilder(builder => builder.UseSetting($"{ReadinessOptions.SectionName}:ReadyKey", _key));

    private static HttpRequestMessage Ready(string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/ready");
        request.Headers.Add(ReadinessOptions.KeyHeader, key);
        return request;
    }
}
