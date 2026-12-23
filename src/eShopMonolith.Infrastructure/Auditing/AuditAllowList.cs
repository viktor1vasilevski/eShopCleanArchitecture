using System.Globalization;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// The properties whose <b>values</b> are recorded; the rest by name only. Names, addresses and texts are personal
/// data: a copy in the audit table would outlive the account's deletion.
/// </summary>
internal static class AuditAllowList
{
    private static readonly HashSet<(Type Entity, string Property)> WithValues =
    [
        (typeof(Product), nameof(Product.Price)),
        (typeof(Product), nameof(Product.Stock)),
        (typeof(Product), nameof(Product.IsActive)),
        (typeof(Order), nameof(Order.Status)),
        (typeof(Payment), nameof(Payment.Status)),
        (typeof(Discount), nameof(Discount.Value)),
        (typeof(Discount), nameof(Discount.StartsAtUtc)),
        (typeof(Discount), nameof(Discount.EndsAtUtc)),
        (typeof(Discount), nameof(Discount.IsEnabled)),
        (typeof(Review), nameof(Review.Status)),
    ];

    public static bool RecordsValuesOf(Type entityType, string property) => WithValues.Contains((entityType, property));

    public static AuditChange Change(Type entityType, string property, object? from, object? to) =>
        RecordsValuesOf(entityType, property) ? new AuditChange(property, Format(from), Format(to)) : new AuditChange(property);

    /// <summary>Culture-independent text: 10.00, 2026-11-13 12:00:00Z, true, Shipped.</summary>
    private static string Format(object? value) => value switch
    {
        null => "(none)",
        decimal d => d.ToString("0.00", CultureInfo.InvariantCulture),
        DateTime t => t.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
