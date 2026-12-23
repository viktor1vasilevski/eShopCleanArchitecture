using System.Globalization;

namespace eShopMonolith.Domain.Constants;

/// <summary>The one currency of every price and total. Amounts are stored as plain numbers, so it is never converted.</summary>
public static class ShopCurrency
{
    /// <summary>ISO 4217, for payment providers.</summary>
    public const string Code = "USD";

    /// <summary>For people: "$1,234.50" – the same on every server and in every background task, whatever its culture.</summary>
    /// <param name="decimals">0 only where cents are noise, e.g. a chart's axis.</param>
    public static string Format(decimal amount, int decimals = 2)
    {
        var number = Math.Abs(amount).ToString($"N{decimals}", CultureInfo.InvariantCulture);
        return amount < 0 ? $"-${number}" : $"${number}";
    }
}
