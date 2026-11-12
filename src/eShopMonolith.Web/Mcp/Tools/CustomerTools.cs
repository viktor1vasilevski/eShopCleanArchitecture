using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace eShopMonolith.Web.Mcp.Tools;

/// <summary>Customers for the MCP client: read-only. Blocking an account stays in the admin pages.</summary>
[McpServerToolType]
public sealed class CustomerTools(ICustomerAdminService customerService)
{
    [McpServerTool(Name = "ListCustomers", Title = "List customers", ReadOnly = true, OpenWorld = false)]
    [Description("Lists registered customers, newest first, with their userId, e-mail, display name, registration "
        + "date, whether they are blocked, and how many orders and reviews they have. The result contains personal "
        + "data: use it only for what was asked.")]
    public async Task<CallToolResult> ListCustomersAsync(
        [Description("Optional text the e-mail address or the display name must contain.")] string? search = null,
        [Description("Page number, starting at 1.")] int page = 1,
        [Description("Customers per page, 1-100.")] int pageSize = ToolDefaults.PageSize,
        CancellationToken cancellationToken = default)
    {
        var request = new CustomerListRequest { Search = search, Page = page, PageSize = pageSize };
        return ToolResults.Ok(await customerService.GetPagedAsync(request, cancellationToken));
    }
}
