namespace eShopMonolith.Application.Responses.Shared;

/// <summary>A <see cref="Result"/> that carries a value when it succeeded. Created with <see cref="Result.Success{T}"/> / <see cref="Result.Failure{T}"/>.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, Error error) : base(isSuccess, error) => _value = value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot access the value of a failed result.");
}
