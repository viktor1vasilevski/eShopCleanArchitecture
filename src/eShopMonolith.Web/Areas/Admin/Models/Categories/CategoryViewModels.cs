using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Web.Models.Shared;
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

    /// <summary>Read-only details shown on the edit page; not posted back.</summary>
    public AuditInfoViewModel? Audit { get; set; }
}

public sealed class CategoryIndexViewModel
{
    public required PagedResult<CategoryListItemResponse> Categories { get; init; }
    public string? Search { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Categories.Page,
        TotalPages = Categories.TotalPages,
        TotalCount = Categories.TotalCount,
        RouteValues = new Dictionary<string, string?> { ["search"] = Search },
    };
}
