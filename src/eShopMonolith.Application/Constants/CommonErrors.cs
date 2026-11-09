using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

/// <summary>Errors that can happen to any entity when saving (see <c>IUnitOfWork</c>).</summary>
public static class CommonErrors
{
    public static readonly Error ConcurrencyConflict = new(
        "Common.ConcurrencyConflict",
        "This item was changed by someone else while you were editing it. Reload it and try again.");

    public static readonly Error Duplicate = new(
        "Common.Duplicate", "An item with the same value already exists.");

    public static readonly Error InUse = new(
        "Common.InUse", "This item is still in use and cannot be deleted.");
}
