using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Discounts;

/// <summary>
/// Create/edit form for a discount. DataAnnotations are for browser-side UX only; the validators and the domain decide.
/// Dates are in the shop's time zone (see <c>ShopTime</c>); the controller converts them to UTC.
/// </summary>
public sealed class DiscountFormViewModel
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(DiscountName.MaxLength)]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Choose a type.")]
    public DiscountType? Type { get; set; } = DiscountType.Percentage;

    [Required(ErrorMessage = "Value is required.")]
    public decimal? Value { get; set; }

    [Required(ErrorMessage = "Choose what the discount is for.")]
    [Display(Name = "Applies to")]
    public DiscountScope? Scope { get; set; } = DiscountScope.Product;

    [Display(Name = "Product")]
    public Guid? ProductId { get; set; }

    [Display(Name = "Category")]
    public Guid? CategoryId { get; set; }

    [Required(ErrorMessage = "Start is required.")]
    [Display(Name = "Starts")]
    public DateTime? StartsAt { get; set; }

    [Display(Name = "Ends")]
    public DateTime? EndsAt { get; set; }

    /// <summary>Edit only: the version of the discount the form was opened with (hidden field).</summary>
    public string? ConcurrencyToken { get; set; }

    /// <summary>The product or category, whichever the scope needs.</summary>
    public Guid TargetId => (Scope == DiscountScope.Category ? CategoryId : ProductId) ?? Guid.Empty;

    /// <summary>Options for the drop-downs; not posted back.</summary>
    public IReadOnlyList<ProductOptionResponse> Products { get; set; } = [];

    /// <summary>Options for the drop-downs; not posted back.</summary>
    public IReadOnlyList<CategoryOptionResponse> Categories { get; set; } = [];

    /// <summary>The shop's time zone, shown next to the date inputs; not posted back.</summary>
    public string TimeZoneName { get; set; } = string.Empty;

    /// <summary>Edit only, read-only; not posted back.</summary>
    public DiscountResponse? Current { get; set; }

    /// <summary>Edit only, read-only; not posted back.</summary>
    public AuditInfoViewModel? Audit { get; set; }
}

public sealed class DiscountIndexViewModel
{
    public required PagedResult<DiscountListItemResponse> Discounts { get; init; }

    public string? Search { get; init; }
    public DiscountStatus? Status { get; init; }

    public bool HasFilters => Search is not null || Status is not null;

    public PagerViewModel Pager => new()
    {
        Page = Discounts.Page,
        TotalPages = Discounts.TotalPages,
        TotalCount = Discounts.TotalCount,
        RouteValues = new Dictionary<string, string?>
        {
            ["search"] = Search,
            ["status"] = Status?.ToString(),
        },
    };
}
