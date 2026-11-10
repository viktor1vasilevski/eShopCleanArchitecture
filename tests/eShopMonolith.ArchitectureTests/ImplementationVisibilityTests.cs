using FluentValidation;
using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// "Program against interfaces": the outside world sees <c>IOrderService</c>, never <c>OrderService</c>. If the
/// implementation is <c>internal</c>, nobody can <c>new</c> it up or depend on it by accident – the only way to get
/// one is DI, which is exactly what makes it replaceable (a fake in tests, another implementation later).
/// </summary>
public sealed class ImplementationVisibilityTests
{
    /// <summary>
    /// Public on purpose. Each entry needs a reason – an allow-list keeps an exception visible instead of weakening the rule.
    /// </summary>
    private static readonly Dictionary<Type, string> PublicByDesign = new()
    {
        // Used by the migrations tooling, the health check (Web) and the integration tests, besides being IUnitOfWork.
        [typeof(eShopMonolith.Infrastructure.Context.AppDbContext)] = "EF Core tooling, health check and tests need the concrete context.",
    };

    [Fact]
    public void Application_service_implementations_are_internal()
    {
        AssertNone(
            ImplementationsOfApplicationInterfaces(ApplicationAssembly).Where(t => t.IsPublic).Select(t => t.FullName!),
            "Application classes that implement an Application interface must be internal (registered in DI only).");
    }

    [Fact]
    public void Infrastructure_implementations_of_application_interfaces_are_internal()
    {
        AssertNone(
            ImplementationsOfApplicationInterfaces(InfrastructureAssembly)
                .Where(t => t.IsPublic && !PublicByDesign.ContainsKey(t))
                .Select(t => t.FullName!),
            "Infrastructure classes that implement an Application interface must be internal (registered in DI only).");
    }

    [Fact]
    public void Validators_are_named_after_what_they_validate()
    {
        // CreateProductRequest -> CreateProductRequestValidator: easy to find, and the convention FluentValidation's
        // assembly scanning and every reader expects.
        var validators = OwnClasses(ApplicationAssembly).Where(t => IsValidator(t)).ToList();

        Assert.NotEmpty(validators);
        AssertNone(
            validators.Where(t => !t.Name.EndsWith("Validator", StringComparison.Ordinal)).Select(t => t.FullName!),
            "FluentValidation validators must end with \"Validator\".");
    }

    /// <summary>
    /// Classes implementing a <b>port</b> – an interface in <c>Application.Interfaces</c> (services, repositories,
    /// unit of work, e-mail sender…). Other Application interfaces, such as <c>IDiscountRequest</c> (shared fields of
    /// two request DTOs), are not ports: DTOs are public by nature.
    /// </summary>
    private static IEnumerable<Type> ImplementationsOfApplicationInterfaces(System.Reflection.Assembly assembly) =>
        OwnClasses(assembly).Where(t => t.GetInterfaces().Any(i => i.Namespace == PortsNamespace));

    private const string PortsNamespace = ApplicationNamespace + ".Interfaces";

    private static bool IsValidator(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(AbstractValidator<>))
                return true;
        }

        return false;
    }
}
