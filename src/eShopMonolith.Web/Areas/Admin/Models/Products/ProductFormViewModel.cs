using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Domain.ValueObjects;
using ProductEntity = eShopMonolith.Domain.Entities.Product;

namespace eShopMonolith.Web.Areas.Admin.Models.Products;

/// <summary>Nullable, so an empty field is "required" instead of silently becoming 0.</summary>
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
    [Display(Name = "Price (USD)")]
    public decimal? Price { get; set; }

    [Required(ErrorMessage = "Stock is required.")]
    [Range(0, int.MaxValue, ErrorMessage = "Stock cannot be negative.")]
    public int? Stock { get; set; }

    [Required(ErrorMessage = "Category is required.")]
    [Display(Name = "Category")]
    public Guid? CategoryId { get; set; }

    /// <summary>Edit only: the version the form was opened with.</summary>
    public string? ConcurrencyToken { get; set; }

    /// <summary>Only without JavaScript: the script stages the file as soon as it is chosen and clears this field.</summary>
    public IFormFile? Image { get; set; }

    /// <summary>An image already sent to the server and waiting for Save, so a form error does not lose it.</summary>
    public Guid? StagedImageId { get; set; }

    [Display(Name = "Remove the image")]
    public bool RemoveImage { get; set; }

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
