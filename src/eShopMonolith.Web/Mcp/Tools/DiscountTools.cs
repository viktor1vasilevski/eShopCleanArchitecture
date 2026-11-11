using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Domain.Enums;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace eShopMonolith.Web.Mcp.Tools;

/// <summary>Discounts for the MCP client. Only creating: changing and deleting stay in the admin pages.</summary>
[McpServerToolType]
public sealed class DiscountTools(
    IDiscountAdminService discountService,
    IValidator<CreateDiscountRequest> createValidator)
{
    [McpServerTool(Name = "CreateDiscount", Title = "Create discount", Destructive = false, OpenWorld = false)]
    [Description("Creates an enabled discount on ONE product or on ALL products of ONE category and returns its "
        + "discountId. It changes the price customers pay from startsAt on. When several discounts apply to a product "
        + "only the best one is used (no stacking). Example - 10% off all soaps: find the category with ListCategories, "
        + "then type=Percentage, value=10, scope=Category, targetId=<categoryId>.")]
    public async Task<CallToolResult> CreateDiscountAsync(
        [Description("A name for the discount, shown to customers next to the price, e.g. \"Autumn sale\".")] string name,
        [Description("Percentage = value is a whole percentage (10 = 10% off). FixedAmount = value is the amount taken off each unit's price.")] DiscountType type,
        [Description("The percentage (whole number, 1-100) or the amount per unit, depending on type.")] decimal value,
        [Description("Product = one product. Category = every product of one category.")] DiscountScope scope,
        [Description("The id (a GUID) of the product (scope=Product, from ListProducts) or of the category (scope=Category, from ListCategories).")] Guid targetId,
        [Description("When the discount starts: ISO 8601 date and time WITH a UTC offset, e.g. 2026-12-01T00:00:00+01:00.")] DateTimeOffset startsAt,
        [Description("Optional end (exclusive), ISO 8601 with a UTC offset. Omit for a discount without an end date.")] DateTimeOffset? endsAt = null,
        CancellationToken cancellationToken = default)
    {
        // The use case works in UTC only; the offset in the argument says which moment is meant.
        var request = new CreateDiscountRequest(
            name ?? string.Empty, type, value, scope, targetId, startsAt.UtcDateTime, endsAt?.UtcDateTime);

        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ToolResults.Invalid(validation);

        var result = await discountService.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? ToolResults.Failed(result.Error)
            : ToolResults.Ok(new { discountId = result.Value, message = "The discount was created." });
    }
}
