namespace Elmahata.Application.Common;

/// <summary>Outcome of an operation that returns a value when it succeeds.</summary>
public sealed class Result<T> : Result
    where T : notnull
{
    private readonly T? _value;

    private Result(T? value, Error? error)
        : base(error)
    {
        _value = value;
    }

    /// <summary>The value of a successful result. Reading it from a failed result is a bug.</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("A failed result has no value.");

    public static Result<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new Result<T>(value, error: null);
    }

    public static new Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new Result<T>(value: default, error);
    }
}
