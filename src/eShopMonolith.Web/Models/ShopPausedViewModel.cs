using System.Globalization;

namespace eShopMonolith.Web.Models;

/// <summary>The free database is used up (<c>FreeDatabase</c>): why the shop is closed and when it opens again.</summary>
public sealed class ShopPausedViewModel
{
    public required string Title { get; init; }

    public required string Reason { get; init; }

    /// <summary>Completes "The shop opens again by itself …".</summary>
    public required string Opens { get; init; }

    public required TimeSpan RetryAfter { get; init; }

    /// <summary>The same in two sentences, for a script that shows it in a page that is already open.</summary>
    public string Message => $"The shop is taking a break: {Reason}. It opens again by itself {Opens}.";

    /// <summary>
    /// The free amount starts anew on the 1st of the month, 00:00 UTC. On the 1st itself the database may still be on its way
    /// back; it is not a new pause, because one day is too short to use up a month's amount.
    /// </summary>
    public static ShopPausedViewModel At(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (today.Day == 1)
        {
            return new ShopPausedViewModel
            {
                Title = "We're opening again",
                Reason = "last month's free database time was used up, and the new month has just begun",
                Opens = "in a few minutes",
                RetryAfter = TimeSpan.FromMinutes(5),
            };
        }

        var opening = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        var days = opening.DayNumber - today.DayNumber;
        var date = opening.ToString("d MMMM", CultureInfo.InvariantCulture);
        return new ShopPausedViewModel
        {
            Title = days == 1 ? "We'll be back tomorrow" : $"We'll be back on {date}",
            Reason = "this month's free database time is used up",
            Opens = days == 1 ? "tomorrow" : $"on {date}, in {days} days",
            RetryAfter = opening.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) - now.UtcDateTime,
        };
    }
}
