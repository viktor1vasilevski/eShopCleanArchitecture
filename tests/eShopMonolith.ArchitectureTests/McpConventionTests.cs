using System.ComponentModel;
using System.Reflection;
using eShopMonolith.Application.Interfaces;
using ModelContextProtocol.Server;
using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// MCP tools are a second user interface next to the admin controllers, so the same rule applies:
/// <b>thin</b> – build the request, call one Application use case, map the <c>Result</c>. A tool with its own data
/// access would be a way around the validators, the transactions and the outbox.
/// </summary>
public sealed class McpConventionTests
{
    private const string ToolsNamespace = "eShopMonolith.Web.Mcp.Tools";

    private static readonly Type[] ToolClasses =
        [.. WebAssembly.GetTypes().Where(t => t.IsDefined(typeof(McpServerToolTypeAttribute), inherit: false))];

    private static readonly MethodInfo[] Tools =
    [
        .. ToolClasses
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.IsDefined(typeof(McpServerToolAttribute), inherit: false)),
    ];

    [Fact]
    public void The_tools_are_exactly_the_agreed_ones()
    {
        // The list is the attack surface of the API key. A new tool – above all one that deletes – is a decision to
        // take on purpose (plan, descriptions, docs), not something that slips in with a commit.
        string[] expected =
        [
            "AddStock", "ApproveReview", "CancelOrder", "CreateCategory", "CreateDiscount", "CreateProduct", "GetCategory", "GetOrder",
            "GetProduct", "ListCategories", "ListCustomers", "ListOrders", "ListPendingReviews", "ListProducts", "MarkOrderShipped",
            "RejectReview", "RemoveProductImage", "SetProductImage", "UpdateCategory", "UpdateProduct",
        ];

        var actual = Tools.Select(m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name).Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Tool_classes_live_in_the_tools_namespace_and_are_sealed()
    {
        Assert.NotEmpty(ToolClasses);

        AssertNone(
            ToolClasses.Where(t => t.Namespace != ToolsNamespace).Select(t => t.FullName!),
            $"MCP tool classes must live in {ToolsNamespace}.");

        AssertNone(
            ToolClasses.Where(t => !t.IsSealed || !t.Name.EndsWith("Tools", StringComparison.Ordinal)).Select(t => t.FullName!),
            "MCP tool classes must be sealed and named ...Tools.");
    }

    [Fact]
    public void Tools_depend_on_application_only_never_on_infrastructure_or_data_access()
    {
        // NetArchTest reads the IL, so this also catches a dependency used only inside a method body.
        var result = TypesOf(WebAssembly).That().ResideInNamespace(ToolsNamespace).Should().NotHaveDependencyOnAny(
            InfrastructureNamespace,
            "Microsoft.EntityFrameworkCore",
            "Microsoft.Data.SqlClient",
            "Dapper",
            "Azure").GetResult();

        AssertSuccess(result, "MCP tools must not depend on Infrastructure, EF Core, SqlClient, Dapper or Azure SDKs.");
    }

    [Fact]
    public void Tools_do_not_use_repositories_or_the_unit_of_work()
    {
        // Constructor parameters and tool parameters are how a tool gets its dependencies.
        var offenders =
            from type in ToolClasses
            from parameter in type.GetConstructors().SelectMany(c => c.GetParameters())
                .Concat(Tools.Where(m => m.DeclaringType == type).SelectMany(m => m.GetParameters()))
            where IsDataAccess(parameter.ParameterType)
            select $"{type.Name}: {parameter.ParameterType.Name} {parameter.Name}";

        AssertNone(offenders, "MCP tools must call Application services, never repositories or IUnitOfWork.");
    }

    [Fact]
    public void Every_tool_and_every_parameter_is_described()
    {
        // The descriptions are the tool's user interface: the model chooses a tool and fills its arguments from them.
        AssertNone(
            Tools.Where(m => string.IsNullOrWhiteSpace(m.GetCustomAttribute<DescriptionAttribute>()?.Description)).Select(m => m.Name),
            "Every MCP tool needs a [Description].");

        var undescribed =
            from tool in Tools
            from parameter in tool.GetParameters()
            where parameter.ParameterType != typeof(CancellationToken)
                && string.IsNullOrWhiteSpace(parameter.GetCustomAttribute<DescriptionAttribute>()?.Description)
            select $"{tool.Name}({parameter.Name})";

        AssertNone(undescribed, "Every MCP tool parameter needs a [Description] (which id, which format).");
    }

    [Fact]
    public void Every_tool_says_whether_it_only_reads_or_may_overwrite()
    {
        // Without the hints a client must assume the worst (or, worse, the best). ReadOnly = true, or an explicit
        // Destructive = true/false, has to be written on every tool.
        var offenders =
            from tool in Tools
            let named = tool.GetCustomAttributesData()
                .Single(a => a.AttributeType == typeof(McpServerToolAttribute))
                .NamedArguments
            let readOnly = named.Any(a => a.MemberName == nameof(McpServerToolAttribute.ReadOnly) && a.TypedValue.Value is true)
            let saysDestructive = named.Any(a => a.MemberName == nameof(McpServerToolAttribute.Destructive))
            where readOnly == saysDestructive // neither, or both
            select tool.Name;

        AssertNone(offenders, "Every MCP tool sets either ReadOnly = true or Destructive = true/false (not both, not neither).");
    }

    [Fact]
    public void Read_only_tools_are_named_list_or_get_and_the_others_are_not()
    {
        // The name promises what the annotation says: nobody expects "ListOrders" to change something.
        var offenders =
            from tool in Tools
            let attribute = tool.GetCustomAttribute<McpServerToolAttribute>()!
            let looksReadOnly = attribute.Name!.StartsWith("List", StringComparison.Ordinal) || attribute.Name.StartsWith("Get", StringComparison.Ordinal)
            where looksReadOnly != attribute.ReadOnly
            select attribute.Name;

        AssertNone(offenders, "List*/Get* tools must be ReadOnly, and only they.");
    }

    private static bool IsDataAccess(Type type) =>
        type == typeof(IUnitOfWork)
        || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRepository<>))
        || type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRepository<>));
}
