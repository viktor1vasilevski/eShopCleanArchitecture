using System.Diagnostics.CodeAnalysis;
using eShopMonolith.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>
/// Exists only in the test app (added as an application part by <see cref="EShopWebApplicationFactory"/>): throws on
/// purpose, so the real exception handling can be tested. The <c>marker</c> route value makes each test's log entries
/// findable in the shared log.
/// </summary>
[Route("__test/throw")]
[SuppressMessage("Performance", "CA1822:Mark members as static",
    Justification = "MVC only discovers instance methods as actions; a static action would be a 404.")]
public sealed class ThrowingTestController : Controller
{
    public const string DomainErrorCode = "Test.RuleBroken";
    public const string DomainErrorMessage = "This test rule was broken.";

    [HttpGet("unexpected/{marker}")]
    public IActionResult Unexpected(string marker) =>
        throw new InvalidOperationException($"Secret internals {marker}");

    [HttpGet("domain/{marker}")]
    public IActionResult Domain(string marker) =>
        throw new DomainException(DomainErrorCode, DomainErrorMessage);

    // No token: the test is about the failed POST being re-executed on the error page, not about anti-forgery.
    [HttpPost("unexpected/{marker}")]
    [IgnoreAntiforgeryToken]
    public IActionResult UnexpectedPost(string marker) =>
        throw new InvalidOperationException($"Secret internals {marker}");

    /// <summary>Waits until the client gives up; the cancellation then surfaces as an exception, as with a slow query.</summary>
    [HttpGet("slow/{marker}")]
    public async Task<IActionResult> Slow(string marker)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, HttpContext.RequestAborted);
        return Ok();
    }
}
