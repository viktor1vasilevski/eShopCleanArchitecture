using System.Reflection;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Shared;
using FluentValidation;
using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// The use case that receives a request validates it; an entrance never does (ADR 0006). So a new controller or MCP
/// tool cannot forget a check it never had to make. The compiler adds the last piece: an injected validator that is
/// never read is warning CS9113, and warnings are errors.
/// </summary>
public sealed class RequestValidationTests
{
    [Fact]
    public void Web_does_not_validate_requests_itself()
    {
        var result = TypesOf(WebAssembly).Should().NotHaveDependencyOn("FluentValidation").GetResult();

        AssertSuccess(result, "Web must not use FluentValidation: the use case checks its own request and returns a ValidationError.");
    }

    [Fact]
    public void Every_use_case_that_receives_a_validated_request_asks_for_its_validator()
    {
        var classes = OwnClasses(ApplicationAssembly).Concat(OwnClasses(InfrastructureAssembly));

        AssertNone(
            MissingValidators(classes),
            "A class implementing an Application interface whose method takes a request with a validator must take "
            + "IValidator<TRequest> in its constructor and check the request first.");
    }

    [Fact]
    public void The_rule_can_fail_a_use_case_without_its_validator_is_found()
    {
        Assert.Equal(
            [$"{typeof(UnvalidatedCustomerService).FullName} needs IValidator<{nameof(ChangeDisplayNameRequest)}>"],
            MissingValidators([typeof(UnvalidatedCustomerService)]));
    }

    private static IEnumerable<string> MissingValidators(IEnumerable<Type> classes)
    {
        var validated = OwnClasses(ApplicationAssembly)
            .Select(ValidatedType)
            .OfType<Type>()
            .ToHashSet();

        foreach (var type in classes)
        {
            var received = type.GetInterfaces()
                .Where(i => i.Namespace == typeof(IUnitOfWork).Namespace)
                .SelectMany(i => i.GetMethods())
                .SelectMany(m => m.GetParameters())
                .Select(p => p.ParameterType)
                .Where(validated.Contains)
                .Distinct();

            var injected = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .SelectMany(c => c.GetParameters())
                .Select(p => p.ParameterType)
                .ToHashSet();

            foreach (var request in received.Where(r => !injected.Contains(typeof(IValidator<>).MakeGenericType(r))))
                yield return $"{type.FullName} needs IValidator<{request.Name}>";
        }
    }

    /// <summary>The <c>T</c> of an <c>AbstractValidator&lt;T&gt;</c>, else <c>null</c>.</summary>
    private static Type? ValidatedType(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(AbstractValidator<>))
                return current.GetGenericArguments()[0];
        }

        return null;
    }

    /// <summary>What the rule must catch: it receives a validated request and has no validator.</summary>
    private sealed class UnvalidatedCustomerService : ICustomerService
    {
        public Task<Result> ChangeDisplayNameAsync(string userId, ChangeDisplayNameRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
