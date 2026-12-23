using System.Globalization;
using eShopMonolith.Domain.Constants;

namespace eShopMonolith.Domain.Tests;

public sealed class ShopCurrencyTests
{
    [Theory]
    [InlineData(30, "$30.00")]
    [InlineData(1234.5, "$1,234.50")]
    [InlineData(0, "$0.00")]
    [InlineData(-5, "-$5.00")]
    public void An_amount_is_shown_in_dollars(decimal amount, string expected)
    {
        Assert.Equal(expected, ShopCurrency.Format(amount));
    }

    [Fact]
    public void Cents_can_be_left_out()
    {
        Assert.Equal("$2,500", ShopCurrency.Format(2500m, decimals: 0));
    }

    [Fact]
    public void The_server_s_culture_does_not_matter()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("mk-MK");

            Assert.Equal("$1,234.50", ShopCurrency.Format(1234.5m));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
