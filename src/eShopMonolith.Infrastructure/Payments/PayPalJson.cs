using System.Text.Json;

namespace eShopMonolith.Infrastructure.Payments;

internal static class PayPalJson
{
    /// <summary>PayPal writes <c>purchase_units</c>.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}
