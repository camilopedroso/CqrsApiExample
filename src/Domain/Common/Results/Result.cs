namespace CqrsApiExample.Domain.Common.Results;

/// <summary>
///     Lets generic code (e.g. the handler decorators) inspect a result and build
///     a failed one without knowing the concrete value type.
/// </summary>
/// <typeparam name="TSelf">The implementing type itself (CRTP), so <see cref="Failure"/> can return it.</typeparam>
public interface IFailureResult<TSelf> where TSelf : IFailureResult<TSelf>
{
    /// <summary>True when the result holds errors instead of a value.</summary>
    bool IsError { get; }

    /// <summary>The errors of a failed result; empty on success.</summary>
    IReadOnlyList<Error> Errors { get; }

    /// <summary>
    ///     Builds a failed result. Static abstract, so <c>ValidationDecorator</c> and
    ///     <c>AuthorizationDecorator</c> can call <c>TResponse.Failure(errors)</c> on a generic type
    ///     without reflection or <c>dynamic</c>.
    /// </summary>
    static abstract TSelf Failure(IReadOnlyList<Error> errors);
}

/// <summary>
///     Either a value or a non-empty list of errors. Expected failures are
///     returned as errors; exceptions are reserved for unexpected ones.
/// </summary>
/// <remarks>
///     Handlers rarely call <see cref="Success"/> or <see cref="Failure"/> directly: the implicit
///     conversions let them write <c>return dto;</c>, <c>return Errors.Users.NotFound;</c> or
///     <c>return errors;</c>. Callers consume it with <see cref="Match{TResult}"/>, which forces
///     both outcomes to be handled.
/// </remarks>
/// <typeparam name="TValue">The type of the value on success.</typeparam>
public sealed class Result<TValue> : IFailureResult<Result<TValue>>
{
    // Default (null for reference types) on a failed result; only read through Value or Match.
    private readonly TValue? _value;

    private Result(TValue value)
    {
        _value = value;
        Errors = [];
    }

    private Result(IReadOnlyList<Error> errors)
    {
        // An empty list would make IsError false on a result that has no value.
        if (errors.Count == 0)
        {
            throw new ArgumentException("A failed result needs at least one error.", nameof(errors));
        }

        Errors = errors;
    }

    /// <summary>
    ///     True when the result holds errors instead of a value.
    /// </summary>
    public bool IsError => Errors.Count > 0;

    /// <summary>
    ///     The errors of a failed result (at least one); empty on success.
    /// </summary>
    public IReadOnlyList<Error> Errors { get; }

    /// <summary>
    ///     The value of a successful result.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The result failed: check <see cref="IsError"/> first, or use <see cref="Match{TResult}"/>.
    /// </exception>
    public TValue Value => IsError
        ? throw new InvalidOperationException("A failed result has no value. Check IsError first.")
        : _value!;

    /// <summary>
    ///     A successful result holding <paramref name="value"/>.
    /// </summary>
    public static Result<TValue> Success(TValue value) => new(value);

    /// <summary>
    ///     A failed result holding <paramref name="errors"/>, which must not be empty.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     <paramref name="errors"/> is empty.
    /// </exception>
    public static Result<TValue> Failure(IReadOnlyList<Error> errors) => new(errors);

    /// <summary>
    ///     Turns the result into a <typeparamref name="TResult"/> by calling exactly one of the
    ///     functions: <paramref name="onValue"/> on success, <paramref name="onError"/> on failure.
    ///     Unlike reading <see cref="Value"/>, it can't forget the failure case.
    /// </summary>
    /// <example>
    ///     In a controller: <c>return result.Match(dto => Ok(dto.ToResponse()), errors => Problem(errors));</c>
    /// </example>
    public TResult Match<TResult>(Func<TValue, TResult> onValue,
                                  Func<IReadOnlyList<Error>, TResult> onError)
    {
        return IsError ? onError(Errors) : onValue(_value!);
    }

    /// <summary>
    ///     Lets a handler <c>return value;</c> for a successful result.
    /// </summary>
    public static implicit operator Result<TValue>(TValue value) => new(value);

    /// <summary>
    ///     Lets a handler <c>return error;</c> for a result with a single error.
    /// </summary>
    public static implicit operator Result<TValue>(Error error) => new([error]);

    /// <summary>
    ///     Lets a handler <c>return errors;</c> for a result with several errors
    ///     (the list must not be empty).
    /// </summary>
    public static implicit operator Result<TValue>(List<Error> errors) => new(errors);
}
