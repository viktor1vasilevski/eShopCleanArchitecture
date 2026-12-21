using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>
/// When the shop's search asks the model and what happens when the model is off, fails or is slow. Distances and
/// ranking need SQL Server: <c>SemanticSearchTests</c> in the integration tests.
/// </summary>
public sealed class CatalogServiceSearchTests : IDisposable
{
    private readonly FakeProductRepository _products = new();
    private readonly FakeRepository<Category> _categories = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly FakeLogger<CatalogService> _logger = new();
    private readonly TestMeterFactory _meters = new();

    public CatalogServiceSearchTests()
    {
        var lamps = Category.Create("Lamps", null);
        _categories.Items.Add(lamps);
        _products.Items.Add(Product.Create("Desk lamp", null, 10m, 1, lamps));
    }

    public void Dispose() => _meters.Dispose();

    private CatalogService CreateService(TimeSpan? timeout = null) =>
        new(_products, _categories, new ProductPricing(new FakeRepository<Discount>(), TimeProvider.System), _embedder,
            _meters.Metrics, _logger)
        {
            EmbeddingTimeout = timeout ?? CatalogService.DefaultEmbeddingTimeout,
        };

    private MetricCollector<long> Outcomes() => new(_meters, ShopTelemetry.Name, "shop.search.semantic");

    [Fact]
    public async Task A_search_text_is_embedded_and_searched_by_meaning()
    {
        using var outcomes = Outcomes();

        var page = await CreateService().GetProductsAsync(new CatalogProductListRequest { Search = "warm" });

        Assert.Equal(["warm"], Assert.Single(_embedder.Calls));
        Assert.NotNull(_products.LastQueryVector);
        Assert.Single(page.Items);
        Assert.Equal(SemanticSearchOutcomes.Used, Assert.Single(outcomes.GetMeasurementSnapshot()).Tags["outcome"]);
    }

    [Fact]
    public async Task Without_a_search_text_the_model_is_not_asked()
    {
        using var outcomes = Outcomes();

        await CreateService().GetProductsAsync(new CatalogProductListRequest());

        Assert.Empty(_embedder.Calls);
        Assert.Null(_products.LastQueryVector);
        Assert.Empty(outcomes.GetMeasurementSnapshot());
    }

    [Fact]
    public async Task Without_a_model_the_search_is_by_name()
    {
        _embedder.IsEnabled = false;
        using var outcomes = Outcomes();

        var page = await CreateService().GetProductsAsync(new CatalogProductListRequest { Search = "Desk" });

        Assert.Empty(_embedder.Calls);
        Assert.Null(_products.LastQueryVector);
        Assert.Equal("Desk lamp", Assert.Single(page.Items).Name);
        Assert.Equal(SemanticSearchOutcomes.Skipped, Assert.Single(outcomes.GetMeasurementSnapshot()).Tags["outcome"]);
    }

    [Fact]
    public async Task When_the_model_fails_the_search_is_by_name_and_the_text_is_not_logged()
    {
        _embedder.Failure = new HttpRequestException("model unreachable");
        using var outcomes = Outcomes();

        var page = await CreateService().GetProductsAsync(new CatalogProductListRequest { Search = "Desk" });

        Assert.Null(_products.LastQueryVector);
        Assert.Equal("Desk lamp", Assert.Single(page.Items).Name);
        Assert.Equal(SemanticSearchOutcomes.Failed, Assert.Single(outcomes.GetMeasurementSnapshot()).Tags["outcome"]);
        var entry = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain("Desk", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_slow_model_is_given_up_and_the_search_is_by_name()
    {
        _embedder.Delay = TimeSpan.FromSeconds(30);
        using var outcomes = Outcomes();

        var page = await CreateService(timeout: TimeSpan.FromMilliseconds(50))
            .GetProductsAsync(new CatalogProductListRequest { Search = "Desk" });

        Assert.Null(_products.LastQueryVector);
        Assert.Single(page.Items);
        Assert.Equal(SemanticSearchOutcomes.Failed, Assert.Single(outcomes.GetMeasurementSnapshot()).Tags["outcome"]);
    }

    [Fact]
    public async Task The_customers_own_cancellation_is_not_turned_into_a_name_search()
    {
        _embedder.Delay = TimeSpan.FromSeconds(30);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateService().GetProductsAsync(new CatalogProductListRequest { Search = "Desk" }, cancelled.Token));
    }

    [Fact]
    public async Task Only_the_first_200_characters_are_sent_to_the_model()
    {
        var search = new string('a', 500);

        await CreateService().GetProductsAsync(new CatalogProductListRequest { Search = search });

        Assert.Equal(CatalogService.MaxEmbeddedSearchLength, Assert.Single(Assert.Single(_embedder.Calls)).Length);
    }
}
