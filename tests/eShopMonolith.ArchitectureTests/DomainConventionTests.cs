using System.Reflection;
using eShopMonolith.Domain.Primitives;
using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// "Rich entities" (CLAUDE.md, architecture.md): state changes only through intent-named methods, so an invariant
/// cannot be bypassed by setting a property from outside. Value objects are immutable.
/// </summary>
public sealed class DomainConventionTests
{
    private static readonly Type[] Entities = [.. OwnClasses(DomainAssembly).Where(t => t.IsSubclassOf(typeof(Entity)))];
    private static readonly Type[] ValueObjects = [.. OwnClasses(DomainAssembly).Where(t => t.IsSubclassOf(typeof(ValueObject)))];

    [Fact]
    public void There_are_entities_and_value_objects_to_check()
    {
        // Guards the other tests: a rule over an empty list always passes.
        Assert.NotEmpty(Entities);
        Assert.NotEmpty(ValueObjects);
    }

    [Fact]
    public void Entities_have_no_public_setters()
    {
        // order.Status = Shipped would skip the rule "only a placed order can be shipped". order.Ship() cannot.
        AssertNone(
            Entities.SelectMany(t => PublicSetters(t).Select(p => $"{t.Name}.{p.Name}")),
            "Entity properties must not have a public set/init accessor – change state through a method.");
    }

    [Fact]
    public void Entities_have_no_public_constructors()
    {
        // A factory (Product.Create(...)) validates and names the intent; a public constructor would allow an
        // entity in an invalid state. EF Core uses the private/protected constructor.
        AssertNone(
            Entities.Where(t => t.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length > 0).Select(t => t.Name),
            "Entities must be created through a static factory method, not a public constructor.");
    }

    [Fact]
    public void Value_objects_are_immutable()
    {
        // A value object is defined by its value: changing it means creating a new one (price.Value = 5 is a bug).
        AssertNone(
            ValueObjects.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.SetMethod is not null)
                .Select(p => $"{t.Name}.{p.Name}")),
            "Value object properties must be get-only.");
    }

    [Fact]
    public void Entities_and_value_objects_are_sealed()
    {
        // No inheritance between concrete domain types: behaviour is composed, not overridden. Sealed also tells the
        // reader "nothing derives from this".
        AssertNone(
            Entities.Concat(ValueObjects).Where(t => !t.IsSealed).Select(t => t.Name),
            "Concrete entities and value objects must be sealed.");
    }

    private static IEnumerable<PropertyInfo> PublicSetters(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true });
}
