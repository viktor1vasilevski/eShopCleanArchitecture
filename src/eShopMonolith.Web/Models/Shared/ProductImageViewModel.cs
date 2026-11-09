namespace eShopMonolith.Web.Models.Shared;

/// <summary>
/// A product picture frame. Until product images arrive (Phase 3) it shows a placeholder with the first letter of the name.
/// </summary>
/// <param name="CssClass">Extra classes for the frame, e.g. the large variant on the product page.</param>
public sealed record ProductImageViewModel(string Name, string? CssClass = null);
