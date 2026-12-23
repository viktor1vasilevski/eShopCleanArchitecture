using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Requests.Product;

namespace eShopMonolith.Web.Areas.Admin.Models.Products;

public sealed class AddStockViewModel
{
    /// <summary>Nullable, so an empty field is "required" instead of silently becoming 0.</summary>
    [Display(Name = "How many arrived?")]
    [Required(ErrorMessage = "Enter how many arrived.")]
    [Range(1, AddStockRequest.MaxQuantity, ErrorMessage = "Enter a number between 1 and 10,000.")]
    public int? Quantity { get; set; }

    /// <summary>The filtered list the admin came from.</summary>
    public string? ReturnUrl { get; set; }

    /// <summary>Read-only; not posted back.</summary>
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Read-only; not posted back.</summary>
    public int CurrentStock { get; set; }
}
