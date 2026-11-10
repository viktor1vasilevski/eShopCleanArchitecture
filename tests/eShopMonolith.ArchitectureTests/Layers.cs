using System.Reflection;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Web.ErrorHandling;
using NetArchTest.Rules;

namespace eShopMonolith.ArchitectureTests;

/// <summary>The four layers (docs/architecture.md, section 1) – assemblies and namespaces in one place.</summary>
internal static class Layers
{
    public const string DomainNamespace = "eShopMonolith.Domain";
    public const string ApplicationNamespace = "eShopMonolith.Application";
    public const string InfrastructureNamespace = "eShopMonolith.Infrastructure";
    public const string WebNamespace = "eShopMonolith.Web";

    // One well-known public type per assembly is enough to load it.
    public static readonly Assembly DomainAssembly = typeof(Entity).Assembly;
    public static readonly Assembly ApplicationAssembly = typeof(IUnitOfWork).Assembly;
    public static readonly Assembly InfrastructureAssembly = typeof(AppDbContext).Assembly;
    public static readonly Assembly WebAssembly = typeof(ErrorHandlingExtensions).Assembly;

    public static Types TypesOf(Assembly assembly) => Types.InAssembly(assembly);

    /// <summary>Turns a failed NetArchTest result into a readable assertion message (the offending types).</summary>
    public static void AssertSuccess(TestResult result, string rule)
    {
        var offenders = result.FailingTypeNames is null ? "" : string.Join(Environment.NewLine, result.FailingTypeNames);
        Assert.True(result.IsSuccessful, $"{rule}{Environment.NewLine}Offending types:{Environment.NewLine}{offenders}");
    }

    /// <summary>The same for a reflection-based rule.</summary>
    public static void AssertNone(IEnumerable<string> offenders, string rule)
    {
        var list = offenders.ToList();
        Assert.True(list.Count == 0, $"{rule}{Environment.NewLine}Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, list)}");
    }

    /// <summary>Concrete classes written by us (no compiler-generated helpers such as closures or regex generators).</summary>
    public static IEnumerable<Type> OwnClasses(Assembly assembly) =>
        assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && !IsCompilerGenerated(t));

    private static bool IsCompilerGenerated(Type type) =>
        type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false)
        || type.Name.Contains('<', StringComparison.Ordinal)
        || (type.DeclaringType is not null && IsCompilerGenerated(type.DeclaringType));
}
