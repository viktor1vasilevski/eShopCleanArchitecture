using eShopMonolith.Application.Requests.Activity;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The read side of the audit trail; the persistence layer writes it with each change.</summary>
public interface IActivityLog
{
    /// <summary>Newest first.</summary>
    Task<PagedResult<ActivityEntryResponse>> GetPagedAsync(ActivityListRequest request, CancellationToken cancellationToken = default);
}
