using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;

namespace eShopMonolith.TestSupport;

/// <summary>
/// The internet as the product image downloader sees it in the tests (Phase 33): every answer is set up by the test,
/// per exact URL, and nothing ever leaves the machine. An URL nobody set up answers 404. Tests use unique URLs (a GUID
/// in the path), so they do not see each other's answers.
/// </summary>
public sealed class FakeImageHost
{
    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _answers = new();

    /// <summary>Every URL the downloader asked for, in order.</summary>
    public ConcurrentQueue<Uri> Requests { get; } = new();

    /// <summary>A unique URL on an allowed host, e.g. <c>https://loremflickr.com/800/600/candle-1a2b…</c>.</summary>
    public static string UniqueUrl(string host = "loremflickr.com", string keyword = "candle") =>
        $"https://{host}/800/600/{keyword}-{Guid.NewGuid():N}";

    public void Serve(string url, byte[] body, string contentType = "image/jpeg", bool sendLength = true) =>
        Answer(url, () =>
        {
            var content = new ByteArrayContent(body);
            content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            if (!sendLength)
                content.Headers.ContentLength = null;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = sendLength ? content : new UnknownLengthContent(content) };
        });

    public void Redirect(string from, string to, HttpStatusCode status = HttpStatusCode.Found) =>
        Answer(from, () =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.Location = new Uri(to, UriKind.RelativeOrAbsolute);
            return response;
        });

    public void Answer(string url, Func<HttpResponseMessage> answer) => _answers[url] = answer;

    /// <summary>A new handler for the downloader's HTTP client; all of them share this host's answers.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    /// <summary>A small JPEG: the right first bytes, padded to <paramref name="size"/>.</summary>
    public static byte[] Jpeg(int size = 2048)
    {
        var bytes = new byte[size];
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }.CopyTo(bytes, 0);
        return bytes;
    }

    private sealed class Handler(FakeImageHost host) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            host.Requests.Enqueue(request.RequestUri!);
            var response = host._answers.TryGetValue(request.RequestUri!.AbsoluteUri, out var answer)
                ? answer()
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    /// <summary>A body without <c>Content-Length</c>, like a chunked response: only counting the bytes can stop it.</summary>
    private sealed class UnknownLengthContent(HttpContent inner) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => inner.CopyToAsync(stream);

        protected override Task<Stream> CreateContentReadStreamAsync() => inner.ReadAsStreamAsync();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
