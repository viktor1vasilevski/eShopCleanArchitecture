using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Domain.ValueObjects;
using ProductEntity = eShopMonolith.Domain.Entities.Product;

namespace eShopMonolith.Web.Areas.Admin.Models.Products;

/// <summary>
/// Create/edit form for a product. DataAnnotations are for browser-side UX only.
/// Properties are nullable so an empty field is reported as "required" instead of silently becoming 0.
/// </summary>
public sealed class ProductFormViewModel
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(ProductName.MaxLength)]
    public string? Name { get; set; }

    [StringLength(ProductEntity.DescriptionMaxLength)]
    [DataType(DataType.MultilineText)]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Price is required.")]
    [Range(typeof(decimal), "0.01", "1000000", ErrorMessage = "Price must be between 0.01 and 1,000,000.")]
    public decimal? Price { get; set; }

    [Required(ErrorMessage = "Stock is required.")]
    [Range(0, int.MaxValue, ErrorMessage = "Stock cannot be negative.")]
    public int? Stock { get; set; }

    [Required(ErrorMessage = "Category is required.")]
    [Display(Name = "Category")]
    public Guid? CategoryId { get; set; }

    /// <summary>Edit only: the version of the product the form was opened with (hidden field).</summary>
    public string? ConcurrencyToken { get; set; }

    /// <summary>Options for the category drop-down; not posted back.</summary>
    public IReadOnlyList<CategoryOptionResponse> Categories { get; set; } = [];

    /// <summary>Edit only, read-only; not posted back.</summary>
    public bool IsActive { get; set; }

    /// <summary>Edit only, read-only; not posted back.</summary>
    public Guid? ProductId { get; set; }

    /// <summary>Edit only, read-only; not posted back. The current image, or <c>null</c>.</summary>
    public Guid? ImageId { get; set; }

    /// <summary>Edit only, read-only; not posted back.</summary>
    public AuditInfoViewModel? Audit { get; set; }
}
