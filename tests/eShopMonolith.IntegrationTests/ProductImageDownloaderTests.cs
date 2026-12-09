using System.Net;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The downloader's rules against SSRF (Phase 33, ADR 0015), each on its own. No app and no Docker: the downloader with
/// a fake HTTP host, so every answer – redirects, sizes, errors – is exactly the one under test.
/// </summary>
public sealed class ProductImageDownloaderTests
{
    private const string UrlNotAllowed = "ProductImage.UrlNotAllowed";
    private const string DownloadFailed = "ProductImage.DownloadFailed";

    private readonly FakeImageHost _host = new();

    private Task<Result<Stream>> DownloadAsync(string url)
    {
        var downloader = new HttpProductImageDownloader(
            new HttpClient(_host.CreateHandler()),
            Microsoft.Extensions.Options.Options.Create(new ProductImageDownloadOptions()),
            NullLogger<HttpProductImageDownloader>.Instance);
        return downloader.DownloadAsync(url);
    }

    private static async Task<byte[]> BytesOf(Result<Stream> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        await using var stream = result.Value;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    [Fact]
    public async Task A_picture_on_an_allowed_host_is_downloaded()
    {
        var url = FakeImageHost.UniqueUrl();
        var picture = FakeImageHost.Jpeg();
        _host.Serve(url, picture);

        Assert.Equal(picture, await BytesOf(await DownloadAsync(url)));
    }

    [Fact]
    public async Task The_redirect_of_loremflickr_to_flickr_is_followed()
    {
        var url = FakeImageHost.UniqueUrl();
        var cached = FakeImageHost.UniqueUrl("loremflickr.com", "cache");
        var photo = FakeImageHost.UniqueUrl("live.staticflickr.com", "photo");
        var picture = FakeImageHost.Jpeg();
        _host.Redirect(url, cached);
        _host.Redirect(cached, photo, HttpStatusCode.MovedPermanently);
        _host.Serve(photo, picture);

        Assert.Equal(picture, await BytesOf(await DownloadAsync(url)));
        Assert.Equal(3, _host.Requests.Count);
    }

    [Fact]
    public async Task A_relative_redirect_is_resolved_against_the_url_that_sent_it()
    {
        var url = FakeImageHost.UniqueUrl();
        var target = $"/cache/{Guid.NewGuid():N}.jpg";
        _host.Redirect(url, target);
        _host.Serve($"https://loremflickr.com{target}", FakeImageHost.Jpeg());

        Assert.True((await DownloadAsync(url)).IsSuccess);
    }

    [Theory]
    [InlineData("http://loremflickr.com/800/600/candle")]
    [InlineData("https://loremflickr.com:8443/800/600/candle")]
    [InlineData("https://example.com/candle.jpg")]
    [InlineData("https://loremflickr.com.evil.example/candle.jpg")]
    [InlineData("https://169.254.169.254/metadata/identity")]
    [InlineData("https://user:secret@loremflickr.com/800/600/candle")]
    [InlineData("ftp://loremflickr.com/candle.jpg")]
    [InlineData("not a url")]
    public async Task A_url_that_is_not_https_on_an_allowed_host_is_refused_without_a_request(string url)
    {
        var result = await DownloadAsync(url);

        Assert.Equal(UrlNotAllowed, result.Error.Code);
        Assert.Empty(_host.Requests);
    }

    [Theory]
    [InlineData("https://169.254.169.254/metadata/identity/oauth2/token")]
    [InlineData("https://internal.example/admin")]
    [InlineData("http://live.staticflickr.com/photo.jpg")]
    public async Task A_redirect_off_the_allowlist_is_refused_before_it_is_followed(string target)
    {
        var url = FakeImageHost.UniqueUrl();
        _host.Redirect(url, target);

        var result = await DownloadAsync(url);

        Assert.Equal(UrlNotAllowed, result.Error.Code);
        Assert.Contains("redirected to", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal([new Uri(url)], _host.Requests);
    }

    [Fact]
    public async Task More_than_five_redirects_give_up()
    {
        var urls = Enumerable.Range(0, 7).Select(_ => FakeImageHost.UniqueUrl()).ToList();
        for (var i = 0; i < urls.Count - 1; i++)
            _host.Redirect(urls[i], urls[i + 1]);
        _host.Serve(urls[^1], FakeImageHost.Jpeg());

        var result = await DownloadAsync(urls[0]);

        Assert.Equal(DownloadFailed, result.Error.Code);
        Assert.Equal(6, _host.Requests.Count); // the first URL and five redirects, the sixth is not followed
    }

    [Fact]
    public async Task A_content_length_above_the_limit_is_refused()
    {
        var url = FakeImageHost.UniqueUrl();
        _host.Serve(url, FakeImageHost.Jpeg((int)ProductImage.MaxSizeInBytes + 1));

        Assert.Equal(DomainErrorCodes.ProductImageTooLarge, (await DownloadAsync(url)).Error.Code);
    }

    [Fact]
    public async Task A_body_above_the_limit_without_a_content_length_is_stopped_while_reading()
    {
        var url = FakeImageHost.UniqueUrl();
        _host.Serve(url, FakeImageHost.Jpeg((int)ProductImage.MaxSizeInBytes + 1), sendLength: false);

        Assert.Equal(DomainErrorCodes.ProductImageTooLarge, (await DownloadAsync(url)).Error.Code);
    }

    [Fact]
    public async Task A_picture_of_exactly_the_limit_is_accepted()
    {
        var url = FakeImageHost.UniqueUrl();
        _host.Serve(url, FakeImageHost.Jpeg((int)ProductImage.MaxSizeInBytes), sendLength: false);

        Assert.Equal(ProductImage.MaxSizeInBytes, (await BytesOf(await DownloadAsync(url))).Length);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task An_error_answer_is_a_clear_failure(HttpStatusCode status)
    {
        var url = FakeImageHost.UniqueUrl();
        _host.Answer(url, () => new HttpResponseMessage(status));

        var result = await DownloadAsync(url);

        Assert.Equal(DownloadFailed, result.Error.Code);
        Assert.Contains(((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture), result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreachable_server_is_a_failure_not_an_exception()
    {
        var url = FakeImageHost.UniqueUrl();
        _host.Answer(url, () => throw new HttpRequestException("No such host."));

        Assert.Equal(DownloadFailed, (await DownloadAsync(url)).Error.Code);
    }
}
