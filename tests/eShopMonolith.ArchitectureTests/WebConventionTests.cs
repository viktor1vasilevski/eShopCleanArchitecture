using System.Reflection;
using eShopMonolith.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// "Thin controllers" (architecture.md): map the form to a request, call one service, map the <c>Result</c> to a
/// view. Data access and transactions belong to the use case in Application, not to the controller.
/// </summary>
public sealed class WebConventionTests
{
    private static readonly Type[] Controllers =
        [.. WebAssembly.GetTypes().Where(t => t.IsClass && t.IsSubclassOf(typeof(ControllerBase)))];

    private static readonly Type[] ViewComponents =
        [.. WebAssembly.GetTypes().Where(t => t.IsClass && t.IsSubclassOf(typeof(ViewComponent)))];

    [Fact]
    public void There_are_controllers_to_check()
    {
        Assert.NotEmpty(Controllers);
    }

    [Fact]
    public void Controllers_are_named_controller_and_are_sealed_or_abstract_bases()
    {
        // MVC routes by the name ("ProductsController" -> /Products), so the suffix is not just style.
        AssertNone(
            Controllers.Where(t => !t.IsAbstract && !t.Name.EndsWith("Controller", StringComparison.Ordinal)).Select(t => t.FullName!),
            "Controller class names must end with \"Controller\".");

        // An abstract base is not a controller of its own (it has no route): the "Base" suffix says so.
        AssertNone(
            Controllers.Where(t => t.IsAbstract && !t.Name.EndsWith("ControllerBase", StringComparison.Ordinal)).Select(t => t.FullName!),
            "Abstract controller bases must end with \"ControllerBase\".");

        AssertNone(
            Controllers.Where(t => !t.IsSealed && !t.IsAbstract).Select(t => t.FullName!),
            "Controllers must be sealed (only abstract bases such as AdminControllerBase are inherited).");
    }

    [Fact]
    public void Controllers_and_view_components_do_not_use_repositories_unit_of_work_or_infrastructure()
    {
        // Constructor and action parameters ([FromServices]) are how a controller gets its dependencies.
        var offenders =
            from type in Controllers.Concat(ViewComponents)
            from parameter in DependencyParameters(type)
            where IsDataAccess(parameter.ParameterType)
            select $"{type.Name}: {parameter.ParameterType.Name} {parameter.Name}";

        AssertNone(offenders, "Controllers and view components must call Application services, never repositories, IUnitOfWork or Infrastructure types.");
    }

    private static IEnumerable<ParameterInfo> DependencyParameters(Type type) =>
        type.GetConstructors().SelectMany(c => c.GetParameters())
            .Concat(type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).SelectMany(m => m.GetParameters()));

    private static bool IsDataAccess(Type type) =>
        type == typeof(IUnitOfWork)
        || IsRepository(type)
        || type.Namespace?.StartsWith(InfrastructureNamespace, StringComparison.Ordinal) == true;

    private static bool IsRepository(Type type) =>
        (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRepository<>))
        || type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRepository<>));
}
