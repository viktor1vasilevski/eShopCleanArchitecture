using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Activity;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// The audit trail for the admin's activity page: one query over <c>AuditEntries</c>, with the actor's e-mail from
/// <c>AspNetUsers</c> (same database, same context).
/// </summary>
internal sealed class ActivityLog(AppDbContext db) : IActivityLog
{
    public async Task<PagedResult<ActivityEntryResponse>> GetPagedAsync(ActivityListRequest request, CancellationToken cancellationToken = default)
    {
        var query = db.Set<AuditEntry>().AsNoTracking();
        if (request.EntityType is { } type)
            query = query.Where(e => e.EntityType == type);
        if (request.EntityId is { } entityId)
            query = query.Where(e => e.EntityId == entityId);
        if (request.ActorUserId is { } actor)
            query = query.Where(e => e.ActorUserId == actor);
        if (request.Channel is { } channel)
            query = query.Where(e => e.Channel == channel);
        if (request.FromUtc is { } from)
            query = query.Where(e => e.OccurredAtUtc >= from);
        if (request.ToUtc is { } to)
            query = query.Where(e => e.OccurredAtUtc < to);

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip(request.Skip)
            .Take(request.PageSize)
            .Select(e => new { Entry = e, Email = db.Users.Where(u => u.Id == e.ActorUserId).Select(u => u.Email).FirstOrDefault() })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(r => new ActivityEntryResponse(
                r.Entry.Id, r.Entry.OccurredAtUtc, r.Entry.ActorUserId, r.Email, r.Entry.ActorKind, r.Entry.Channel, r.Entry.Action,
                r.Entry.EntityType, r.Entry.EntityId, r.Entry.ReadChanges(), r.Entry.TraceId))
            .ToList();

        return new PagedResult<ActivityEntryResponse>(items, request.Page, request.PageSize, totalCount);
    }
}
