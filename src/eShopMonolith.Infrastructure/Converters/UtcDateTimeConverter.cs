using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace eShopMonolith.Infrastructure.Converters;

/// <summary>
/// SQL Server's <c>datetime2</c> does not store a time zone, so EF Core reads values back as
/// <see cref="DateTimeKind.Unspecified"/>. All our timestamps are UTC, so mark them as such on read.
/// </summary>
internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value.ToUniversalTime(), DateTimeKind.Utc),
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
