using eShopMonolith.Domain.Enums;
using DiscountEntity = eShopMonolith.Domain.Entities.Discount;

namespace eShopMonolith.Application.Responses.Discount;

/// <summary>A discount for the edit form.</summary>
/// <param name="ConcurrencyToken">Opaque value to send back with an update (see <c>UpdateDiscountRequest</c>).</param>
public sealed record DiscountResponse(
    Guid Id,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid TargetId,
    string TargetName,
    DateTime StartsAtUtc,
    DateTime? EndsAtUtc,
    bool IsEnabled,
    DiscountStatus Status,
    string ConcurrencyToken,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc)
{
    public string Label => DiscountEntity.FormatLabel(Type, Value);
}
