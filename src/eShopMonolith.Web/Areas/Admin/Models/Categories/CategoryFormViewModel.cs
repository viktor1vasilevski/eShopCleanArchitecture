using System.ComponentModel.DataAnnotations;
using eShopMonolith.Domain.ValueObjects;
using CategoryEntity = eShopMonolith.Domain.Entities.Category;

namespace eShopMonolith.Web.Areas.Admin.Models.Categories;

/// <summary>Create/edit form for a category. DataAnnotations are for browser-side UX only.</summary>
public sealed class CategoryFormViewModel
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(CategoryName.MaxLength)]
    public string? Name { get; set; }

    [StringLength(CategoryEntity.DescriptionMaxLength)]
    [DataType(DataType.MultilineText)]
    public string? Description { get; set; }

    /// <summary>Edit only: the version the form was opened with.</summary>
    public string? ConcurrencyToken { get; set; }

    /// <summary>Read-only details shown on the edit page; not posted back.</summary>
    public AuditInfoViewModel? Audit { get; set; }

    /// <summary>Edit only, read-only like <see cref="Audit"/>.</summary>
    public int ProductCount { get; set; }
}
