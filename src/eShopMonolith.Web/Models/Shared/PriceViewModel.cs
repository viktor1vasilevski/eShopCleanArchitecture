using eShopMonolith.Domain.Services;

namespace eShopMonolith.Web.Models.Shared;

/// <summary>A price for the <c>_Price</c> partial: the current price, and the old one crossed out when discounted.</summary>
/// <param name="CssClass">The class of the current price, e.g. <c>shop-price</c> (card) or <c>shop-detail-price</c> (product page).</param>
public sealed record PriceViewModel(PriceQuote Price, string CssClass = "shop-price");
