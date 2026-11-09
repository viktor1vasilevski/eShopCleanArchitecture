using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Responses;

public sealed class ResultTests
{
    private static readonly Error SomeError = new("Test.Failed", "Something failed.");

    [Fact]
    public void Success_carries_the_value_and_no_error()
    {
        var result = Result.Success(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_carries_the_error()
    {
        var result = Result.Failure<int>(SomeError);

        Assert.True(result.IsFailure);
        Assert.Equal(SomeError, result.Error);
    }

    [Fact]
    public void Reading_the_value_of_a_failure_throws()
    {
        var result = Result.Failure<int>(SomeError);

        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Failure_without_an_error_is_not_allowed()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
    }
}
