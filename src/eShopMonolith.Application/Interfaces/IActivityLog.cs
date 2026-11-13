using eShopMonolith.Application.Requests.Activity;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The audit trail, for the admin: who changed what, when, and through which door. Written by the persistence layer in
/// the same transaction as each change; this is the read side. Implemented in Infrastructure (it joins the actor's
/// Identity account for the e-mail).
/// </summary>
public interface IActivityLog
{
    /// <summary>Newest first, with the filters of <paramref name="request"/>.</summary>
    Task<PagedResult<ActivityEntryResponse>> GetPagedAsync(ActivityListRequest request, CancellationToken cancellationToken = default);
}
