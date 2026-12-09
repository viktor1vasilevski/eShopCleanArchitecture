using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Helpers;

/// <summary>
/// Turns a <see cref="DomainException"/> into a failed <see cref="Result"/>. Any other exception is a bug and keeps
/// propagating.
/// </summary>
public static class DomainResult
{
    public static Result Try(Action action)
    {
        try
        {
            action();
            return Result.Success();
        }
        catch (DomainException ex)
        {
            return Result.Failure(ToError(ex));
        }
    }

    public static Result<T> Try<T>(Func<T> func)
    {
        try
        {
            return Result.Success(func());
        }
        catch (DomainException ex)
        {
            return Result.Failure<T>(ToError(ex));
        }
    }

    public static Error ToError(DomainException ex) => new(ex.Code, ex.Message);
}
