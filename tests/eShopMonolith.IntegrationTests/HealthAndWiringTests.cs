using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class HealthAndWiringTests(EShopWebApplicationFactory factory)
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_report_healthy(string path)
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unit_of_work_is_the_same_context_the_repositories_use()
    {
        // One context per request is what makes "one SaveChanges = one transaction" true for every repository.
        await using var scope = factory.Services.CreateAsyncScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Same(context, unitOfWork);
    }

    [Fact]
    public async Task Every_model_change_has_a_migration()
    {
        // A changed configuration without "dotnet ef migrations add" would work in no environment that migrates:
        // the tables would not match the model. EF Core compares the model with the last migration's snapshot.
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(context.Database.HasPendingModelChanges(), "The model has changes without a migration.");
    }

    [Fact]
    public async Task Sql_commands_are_not_logged_outside_development()
    {
        // Every query is already a SQL span in the trace. Logging each one as well (EF Core's "Executed DbCommand" at
        // Information) doubled the telemetry and its cost in Application Insights (found after run #278).
        using var client = factory.CreateClientWithoutRedirects();

        await client.GetAsync("/");

        Assert.DoesNotContain(factory.Logs.Entries, e =>
            e.Category == "Microsoft.EntityFrameworkCore.Database.Command" && e.Level < LogLevel.Warning);
    }

    [Fact]
    public async Task Unknown_page_shows_the_friendly_404()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync("/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Page not found", await response.Content.ReadAsStringAsync());
    }
}
