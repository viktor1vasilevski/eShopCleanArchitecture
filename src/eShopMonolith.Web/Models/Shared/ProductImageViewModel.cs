namespace eShopMonolith.Web.Models.Shared;

/// <summary>A product picture, or a placeholder with the first letter of the name when there is no image.</summary>
/// <param name="CssClass">Extra classes for the frame, e.g. the large variant on the product page.</param>
/// <param name="Eager">Load immediately instead of lazily (for the main image above the fold).</param>
public sealed record ProductImageViewModel(Guid ProductId, Guid? ImageId, string Name, string? CssClass = null, bool Eager = false);
