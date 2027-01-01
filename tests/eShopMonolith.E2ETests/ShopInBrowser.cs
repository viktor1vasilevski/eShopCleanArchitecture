using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.E2ETests;

/// <summary>
/// The shop as a browser sees it: the real app (the same test host as the integration tests – SQL Server and Azurite in
/// Testcontainers) on <b>Kestrel</b> over <b>HTTPS</b>, and one headless Chromium for the whole run.
/// <para>
/// <c>TestServer</c> (the integration tests) has no network port, so a browser cannot reach it; .NET 10's
/// <c>WebApplicationFactory.UseKestrel</c> starts the app on a real socket instead. HTTPS as in production: the
/// cookies are <c>Secure</c>, and the CSP and HSTS behave as they do for real users. The certificate is made in memory
/// for this run; the browser is told to accept it.
/// </para>
/// </summary>
public sealed class ShopInBrowser : IAsyncLifetime
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private BankPage? _bankPage;
    private X509Certificate2? _bankCertificate;

    /// <summary>The host behind the browser: its services, captured e-mails and helpers (catalog, admins).</summary>
    public EShopWebApplicationFactory App { get; } = new();

    /// <summary>Where the browser reaches the app, e.g. <c>https://localhost:53817</c> (a free port, chosen at start).</summary>
    public string BaseUrl { get; private set; } = string.Empty;

    /// <summary>Traces of failed tests (screenshots, DOM, network): open one with <c>playwright.ps1 show-trace</c>.</summary>
    public static string TraceDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "playwright-traces");

    /// <summary>Claude's host: unreachable for the test browser, so a test can never talk to the real service.</summary>
    public const string ClaudeHost = "claude.ai";

    public async Task InitializeAsync()
    {
        // Before the host starts: port 0 lets the operating system choose a free port.
        using var certificate = CreateLocalhostCertificate();
        var certificateHash = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        App.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
        {
            listen.Protocols = HttpProtocols.Http1AndHttp2;
            listen.UseHttps(X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), password: null));
        }));
        await App.InitializeAsync();
        _bankCertificate = X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), password: null);
        _bankPage = await BankPage.StartAsync(App.Bank, _bankCertificate);

        var address = new Uri(App.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single());
        BaseUrl = $"https://localhost:{address.Port}";
        // The helpers that arrange data over HTTP (a customer with an order) reach this port and trust only this run's
        // certificate.
        App.NetworkClient = () => CreateNetworkClient(BaseUrl, certificateHash);

        // Downloads Chromium once per machine (a no-op when it is there). The build agent also installs the system
        // libraries it needs (azure-pipelines.yml).
        var installed = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (installed != 0)
            throw new InvalidOperationException($"Installing Chromium for Playwright failed (exit code {installed}).");

        _playwright = await Playwright.CreateAsync();
        // E2E_HEADED=1: a visible window, each step slowed down, to watch a test (for learning or debugging). Never in
        // the pipeline – it runs headless by default.
        var headed = Environment.GetEnvironmentVariable("E2E_HEADED") == "1";
        _browser = await _playwright.Chromium.LaunchAsync(new()
        {
            Headless = !headed,
            SlowMo = headed ? 500 : 0,
            // The browser cannot reach the real Claude: claude.ai does not resolve. Page.RouteAsync is not enough – it does
            // not see a navigation that follows a redirect (the consent's "Allow"), which went to the real site.
            Args = [$"--host-resolver-rules=MAP {ClaudeHost} ~NOTFOUND, MAP {BankPage.Host} 127.0.0.1"],
        });

        // A slow build agent: assertions wait up to 10 s for the page to get there (auto-waiting, never a sleep).
        Assertions.SetDefaultExpectTimeout(10_000);
    }

    /// <summary>
    /// Runs one test in a fresh browser context (no cookies from other tests) with a page at <see cref="BaseUrl"/>.
    /// The test fails on <b>any</b> console error or uncaught script error on any page it opened – a CSP violation is
    /// a console error in Chromium, so this catches a blocked "Allow" on the consent page and every bug like it. A failed test
    /// leaves a trace in <see cref="TraceDirectory"/>. <paramref name="viewport"/>: e.g. a phone screen; Playwright's default
    /// (1280 × 720) otherwise. <paramref name="expectedProblem"/>: a part of the one console error that the test wants.
    /// </summary>
    public async Task RunAsync(Func<IPage, Task> test, ViewportSize? viewport = null, string? expectedProblem = null, [CallerMemberName] string name = "")
    {
        var options = new BrowserNewContextOptions { BaseURL = BaseUrl, IgnoreHTTPSErrors = true };
        if (viewport is not null)
            options.ViewportSize = viewport;

        await using var context = await Browser.NewContextAsync(options);
        var problems = new ConcurrentQueue<string>();
        context.Console += (_, message) =>
        {
            if (message.Type == "error" && (expectedProblem is null || !message.Text.Contains(expectedProblem, StringComparison.Ordinal)))
                problems.Enqueue($"Console error on {message.Page?.Url}: {message.Text}");
        };
        context.WebError += (_, error) => problems.Enqueue($"Script error: {error.Error}");

        await context.Tracing.StartAsync(new() { Title = name, Screenshots = true, Snapshots = true });
        try
        {
            await test(await context.NewPageAsync());
            Assert.True(problems.IsEmpty, "The browser reported problems:\n" + string.Join('\n', problems));
            await context.Tracing.StopAsync();
        }
        catch (Exception failure)
        {
            await context.Tracing.StopAsync(new() { Path = Path.Combine(TraceDirectory, $"{name}.zip") });
            // What the browser reported often explains a timeout (e.g. a navigation blocked by the CSP).
            if (!problems.IsEmpty && failure is not Xunit.Sdk.XunitException)
                throw new InvalidOperationException("The browser reported problems:\n" + string.Join('\n', problems), failure);

            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null)
            await _browser.DisposeAsync();
        _playwright?.Dispose();
        if (_bankPage is not null)
            await _bankPage.DisposeAsync();
        _bankCertificate?.Dispose();
        await App.DisposeAsync();
    }

    private static HttpClient CreateNetworkClient(string baseUrl, string certificateHash) =>
        new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            SslOptions =
            {
                RemoteCertificateValidationCallback = (_, presented, _, _) =>
                    presented?.GetCertHashString(HashAlgorithmName.SHA256) == certificateHash,
            },
        })
        {
            BaseAddress = new Uri(baseUrl),
        };

    private IBrowser Browser => _browser ?? throw new InvalidOperationException("The browser has not started.");

    // Valid for this run only, for localhost and 127.0.0.1, server authentication only.
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The certificate is returned; the caller disposes it.")]
    private static X509Certificate2 CreateLocalhostCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }
}
