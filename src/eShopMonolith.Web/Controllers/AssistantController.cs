using System.Globalization;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Assistant;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Assistant;
using eShopMonolith.Web.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

/// <summary>The side panel's one call. JSON, but still a cookie request, so it carries the anti-forgery token.</summary>
[Authorize(Roles = Roles.Customer)]
[Route("assistant")]
public sealed class AssistantController(IShoppingAssistant assistant) : Controller
{
    [HttpPost("messages")]
    [EnableRateLimiting(RateLimitPolicies.Assistant)]
    public async Task<IActionResult> Messages([FromBody] AssistantMessageModel model, CancellationToken cancellationToken)
    {
        var result = await assistant.AskAsync(User.GetUserId()!, model.ToRequest(), cancellationToken);
        return result.IsSuccess ? Ok(ToAnswer(result.Value)) : Failure(result.Error);
    }

    private AssistantAnswerModel ToAnswer(AssistantReply reply) => new(
        reply.Text,
        reply.Products
            .Select(p => new AssistantCardModel(
                p.Name,
                Url.Action(nameof(ProductsController.Details), "Products", new { area = "", id = p.Id })!,
                Url.ProductImage(p.Id, p.ImageId),
                p.Price.FinalPrice.ToString("N2", CultureInfo.CurrentCulture),
                p.Price.HasDiscount ? p.Price.ListPrice.ToString("N2", CultureInfo.CurrentCulture) : null,
                p.IsInStock))
            .ToList(),
        reply.RemainingToday);

    private ObjectResult Failure(Error error)
    {
        var status = error switch
        {
            ValidationError => StatusCodes.Status400BadRequest,
            _ when error == AssistantErrors.DailyLimitReached => StatusCodes.Status429TooManyRequests,
            _ when error == AssistantErrors.NotAvailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status403Forbidden,
        };
        return StatusCode(status, new AssistantErrorModel(error.Message));
    }
}
