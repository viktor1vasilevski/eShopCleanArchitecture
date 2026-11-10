using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// "Dependencies point inwards" (Clean Architecture). Project references already stop Domain from referencing
/// Application, but they do <b>not</b> stop a NuGet package (EF Core, Azure SDK) from creeping into an inner layer.
/// NetArchTest reads the compiled IL, so it also catches a dependency used only inside a method body.
/// </summary>
public sealed class LayerDependencyTests
{
    [Fact]
    public void Domain_depends_on_no_other_layer_and_no_framework()
    {
        // The domain is plain C#: the business rules must not change because a database or web framework does.
        var result = TypesOf(DomainAssembly).Should().NotHaveDependencyOnAny(
            ApplicationNamespace,
            InfrastructureNamespace,
            WebNamespace,
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore",
            "Microsoft.Extensions",
            "FluentValidation",
            "Azure").GetResult();

        AssertSuccess(result, "Domain must not depend on other layers, EF Core, ASP.NET Core, Microsoft.Extensions, FluentValidation or Azure.");
    }

    [Fact]
    public void Application_depends_on_no_outer_layer_and_no_data_access_or_web_framework()
    {
        // Decision 1 in OVERVIEW.md: data access only through IRepository<T> / IUnitOfWork, so the use cases can be
        // tested with fakes and the database technology stays an Infrastructure detail. Configuration comes in as
        // options classes bound in Infrastructure/Web, never as IConfiguration.
        var result = TypesOf(ApplicationAssembly).Should().NotHaveDependencyOnAny(
            InfrastructureNamespace,
            WebNamespace,
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "Microsoft.Data.SqlClient",
            "Microsoft.AspNetCore",
            "Microsoft.Extensions.Configuration",
            "Azure",
            // Telemetry uses System.Diagnostics (ActivitySource, Meter); exporting is the host's job (Phase 9).
            "OpenTelemetry").GetResult();

        AssertSuccess(result, "Application must not depend on Infrastructure, Web, EF Core, Dapper, SqlClient, ASP.NET Core, IConfiguration, Azure SDKs or OpenTelemetry.");
    }

    [Fact]
    public void The_rules_can_fail_infrastructure_really_uses_ef_core()
    {
        // A rule that can never fail proves nothing. Infrastructure does use EF Core, so the same check must fail
        // there – this shows the dependency scan actually sees the IL (and that the assemblies are loaded).
        var result = TypesOf(InfrastructureAssembly).Should().NotHaveDependencyOn("Microsoft.EntityFrameworkCore").GetResult();

        Assert.False(result.IsSuccessful);
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_web()
    {
        // Infrastructure implements Application's interfaces; it must not know about controllers, views or MVC.
        // (ASP.NET Core Identity is allowed: it is a persistence concern here – AppUser lives in the AppDbContext.)
        var result = TypesOf(InfrastructureAssembly).Should().NotHaveDependencyOnAny(
            WebNamespace,
            "Microsoft.AspNetCore.Mvc").GetResult();

        AssertSuccess(result, "Infrastructure must not depend on Web or ASP.NET Core MVC.");
    }
}
