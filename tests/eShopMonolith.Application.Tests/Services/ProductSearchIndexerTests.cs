using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ProductSearchIndexerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeProductSearchIndex _index = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    private ProductSearchIndexer CreateIndexer() =>
        new(_index, _embedder, _unitOfWork, new FakeTimeProvider(Now), NullLogger<ProductSearchIndexer>.Instance);

    private void AddStale(int count)
    {
        for (var i = 0; i < count; i++)
            _index.Stale.Add(new ProductSearchSource { ProductId = Guid.NewGuid(), Text = $"Product {i}. Category: Lamps." });
    }

    [Fact]
    public async Task Without_a_model_it_does_not_even_look_at_the_database()
    {
        _embedder.IsEnabled = false;
        AddStale(3);

        var found = await CreateIndexer().IndexStaleAsync();

        Assert.Equal(0, found);
        Assert.Equal(0, _index.StaleQueries);
    }

    [Fact]
    public async Task Nothing_stale_means_no_call_to_the_model_and_no_save()
    {
        var found = await CreateIndexer().IndexStaleAsync();

        Assert.Equal(0, found);
        Assert.Empty(_embedder.Calls);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Stale_products_are_embedded_in_one_call_and_saved_with_the_text_they_came_from()
    {
        AddStale(3);

        var found = await CreateIndexer().IndexStaleAsync();

        Assert.Equal(3, found);
        Assert.Equal(_index.Stale.Select(s => s.Text), Assert.Single(_embedder.Calls));
        Assert.Equal(_index.Stale.Select(s => (s.ProductId, s.Text)), _index.Stored.Select(v => (v.ProductId, v.Text)));
        Assert.All(_index.Stored, v => Assert.Equal(v.Text.Length, Assert.Single(v.Vector)));
        Assert.Equal(Now.UtcDateTime, _index.StoredAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task One_round_takes_at_most_one_batch()
    {
        AddStale(IProductSearchIndexer.BatchSize + 5);

        var found = await CreateIndexer().IndexStaleAsync();

        Assert.Equal(IProductSearchIndexer.BatchSize, _index.LastMax);
        Assert.Equal(IProductSearchIndexer.BatchSize, found);
    }

    [Fact]
    public async Task A_model_that_returns_too_few_vectors_stores_nothing()
    {
        AddStale(2);
        _embedder.DropOne = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateIndexer().IndexStaleAsync());

        Assert.Empty(_index.Stored);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_failing_model_is_left_to_the_background_work_to_report()
    {
        AddStale(1);
        _embedder.Failure = new HttpRequestException("model unreachable");

        await Assert.ThrowsAsync<HttpRequestException>(() => CreateIndexer().IndexStaleAsync());

        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Another_instance_saving_first_is_not_an_error()
    {
        AddStale(2);
        _unitOfWork.NextResult = Result.Failure(CommonErrors.Duplicate);

        var found = await CreateIndexer().IndexStaleAsync();

        Assert.Equal(2, found);
    }
}
