using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Activity;
using eShopMonolith.Web.Areas.Admin.Models.Activity;
using eShopMonolith.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>The audit trail: who changed what, when, and through which door (browser, Claude, background).</summary>
public sealed class ActivityController(IActivityLog activityLog, ShopTime shopTime) : AdminControllerBase
{
    /// <param name="from">First day to show, in the shop's time zone (inclusive).</param>
    /// <param name="to">Last day to show, in the shop's time zone (inclusive: the whole day).</param>
    [HttpGet]
    public async Task<IActionResult> Index(
        string? entityType, Guid? entityId, string? actor, AuditChannel? channel, DateOnly? from, DateOnly? to, int page = 1,
        CancellationToken cancellationToken = default)
    {
        var request = new ActivityListRequest
        {
            EntityType = string.IsNullOrWhiteSpace(entityType) ? null : entityType.Trim(),
            EntityId = entityId,
            ActorUserId = string.IsNullOrWhiteSpace(actor) ? null : actor.Trim(),
            Channel = channel,
            FromUtc = from is { } first ? shopTime.ToUtc(first.ToDateTime(TimeOnly.MinValue)) : null,
            // "To 13 Nov" means up to the end of that day: exclusive at the next midnight.
            ToUtc = to is { } last ? shopTime.ToUtc(last.AddDays(1).ToDateTime(TimeOnly.MinValue)) : null,
            Page = page,
        };

        var entries = await activityLog.GetPagedAsync(request, cancellationToken);
        return View(new ActivityIndexViewModel
        {
            Entries = entries,
            EntityType = request.EntityType,
            EntityId = entityId,
            Actor = request.ActorUserId,
            Channel = channel,
            From = from,
            To = to,
        });
    }
}
