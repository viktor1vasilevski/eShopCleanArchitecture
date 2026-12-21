using System.Linq.Expressions;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Helpers;

/// <summary>
/// The text a product's vector is made from: name, category and description carry its meaning; price and stock do not.
/// An expression, so the database builds the very same text when it looks for stale vectors.
/// </summary>
public static class ProductSearchText
{
    public static readonly Expression<Func<Product, ProductSearchSource>> Source = p => new ProductSearchSource
    {
        ProductId = p.Id,
        Text = p.Name.Value + ". Category: " + p.Category.Name.Value + "."
            + (p.Description == null ? string.Empty : " " + p.Description),
    };
}
