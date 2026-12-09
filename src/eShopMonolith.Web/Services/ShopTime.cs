using eShopMonolith.Web.Options;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Web.Services;

/// <summary>Only the Web layer knows local time; Application and the database see UTC only.</summary>
public sealed class ShopTime(IOptions<ShopOptions> options)
{
    // IANA ids ("Europe/Skopje") work on Linux and on Windows (.NET converts them with ICU).
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    /// <summary>For labels next to date inputs, e.g. "Europe/Skopje".</summary>
    public string ZoneName => _zone.Id;

    public DateTime ToUtc(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        // A time skipped when the clocks go forward does not exist; move it past the gap instead of failing.
        if (_zone.IsInvalidTime(unspecified))
            unspecified = unspecified.AddHours(1);

        return TimeZoneInfo.ConvertTimeToUtc(unspecified, _zone);
    }

    public DateTime? ToUtc(DateTime? local) => local is { } value ? ToUtc(value) : null;

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    public DateTime? ToLocal(DateTime? utc) => utc is { } value ? ToLocal(value) : null;

    /// <summary>
    /// "until 15 Dec" for customers. An end at midnight means "through the day before" (the end is exclusive),
    /// any other time is shown with the hour: "until 15 Dec, 18:00".
    /// </summary>
    public string FormatUntil(DateTime endsAtUtc)
    {
        var local = ToLocal(endsAtUtc);
        return local.TimeOfDay == TimeSpan.Zero
            ? $"until {local.AddDays(-1):d MMM}"
            : $"until {local:d MMM, HH:mm}";
    }
}
