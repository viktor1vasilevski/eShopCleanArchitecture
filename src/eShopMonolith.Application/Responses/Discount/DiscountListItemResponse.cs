using eShopMonolith.Domain.Enums;
using DiscountEntity = eShopMonolith.Domain.Entities.Discount;

namespace eShopMonolith.Application.Responses.Discount;

/// <summary>A discount in the admin list.</summary>
/// <param name="TargetName">The product's or the category's name (through the navigation).</param>
/// <param name="Status">The status at the moment the list was loaded.</param>
public sealed record DiscountListItemResponse(
    Guid Id,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid TargetId,
    string TargetName,
    DateTime StartsAtUtc,
    DateTime? EndsAtUtc,
    DiscountStatus Status)
{
    public string Label => DiscountEntity.FormatLabel(Type, Value);
}
