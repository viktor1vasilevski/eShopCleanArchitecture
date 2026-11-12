using eShopMonolith.Web.Options;
using eShopMonolith.Web.Services;

namespace eShopMonolith.Web.Extensions;

/// <summary>The shop's time zone (<see cref="ShopOptions"/>) and <see cref="ShopTime"/>, which converts to and from it.</summary>
public static class ShopTimeExtensions
{
    public static IServiceCollection AddShopTime(this IServiceCollection services, IConfiguration configuration)
    {
        // An unknown time zone fails at startup, not at the first page that shows a date.
        services.AddOptions<ShopOptions>()
            .Bind(configuration.GetSection(ShopOptions.SectionName))
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), $"{ShopOptions.SectionName}:TimeZone is not a known time zone.")
            .ValidateOnStart();

        return services.AddSingleton<ShopTime>();
    }
}
