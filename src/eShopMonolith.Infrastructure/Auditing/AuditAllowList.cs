using System.Globalization;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// The properties whose <b>values</b> (old → new) the audit trail records. Every other change is recorded by name only:
/// names, addresses and review texts are personal data, and a copy in the audit table would outlive what account
/// deletion removes. What is here answers the questions an audit is for – "who set the price to 1.00?", "who cancelled
/// this order?" – and is not about a person.
/// </summary>
internal static class AuditAllowList
{
    private static readonly HashSet<(Type Entity, string Property)> WithValues =
    [
        (typeof(Product), nameof(Product.Price)),
        (typeof(Product), nameof(Product.Stock)),
        (typeof(Product), nameof(Product.IsActive)),
        (typeof(Order), nameof(Order.Status)),
        (typeof(Discount), nameof(Discount.Value)),
        (typeof(Discount), nameof(Discount.StartsAtUtc)),
        (typeof(Discount), nameof(Discount.EndsAtUtc)),
        (typeof(Discount), nameof(Discount.IsEnabled)),
        (typeof(Review), nameof(Review.Status)),
    ];

    public static bool RecordsValuesOf(Type entityType, string property) => WithValues.Contains((entityType, property));

    /// <summary>A change of <paramref name="property"/>: with its values if they are allowed, by name otherwise.</summary>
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
