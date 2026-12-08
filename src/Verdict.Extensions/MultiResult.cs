using System;

namespace Verdict.Extensions;

/// <summary>
/// Represents the result of an operation that can either succeed with a value or fail with multiple errors.
/// Implemented as a readonly struct for performance with support for multiple errors.
/// IMPORTANT: If the result contains pooled errors (from Create(IEnumerable)), call DisposeErrors() when done
/// to return the array to the pool. Do not use 'using' statement as structs are copied by value.
/// </summary>
/// <typeparam name="T">The type of the success value.</typeparam>
public readonly struct MultiResult<T> : IBoxedResult, IBoxedMultiResult
{
    private readonly T _value;
    private readonly ErrorCollection _errors;
    private readonly bool _isSuccess;

    /// <summary>
    /// Gets a value indicating whether the result represents a success.
    /// </summary>
    public bool IsSuccess => _isSuccess;

    /// <summary>
    /// Gets a value indicating whether the result represents a failure.
    /// </summary>
    public bool IsFailure => !_isSuccess;

    /// <summary>
    /// Gets the success value.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when accessing Value on a failed result.</exception>
    public T Value
    {
        get
        {
            if (!_isSuccess)
            {
                // RawCount, because Count throws once the errors are released and
                // the caller asked about the value, not the errors.
                throw new InvalidOperationException(_errors.IsDisposed
                    ? "Cannot access Value on a failed result. Its errors were already released."
                    : $"Cannot access Value on a failed result. {_errors.RawCount} error(s) occurred.");
            }
            return _value;
        }
    }

    /// <summary>
    /// Gets the errors as a read-only span.
    /// </summary>
    public ReadOnlySpan<Error> Errors => _errors.AsSpan();

    /// <summary>
    /// Gets the number of errors.
    /// </summary>
    public int ErrorCount => _errors.Count;

    /// <summary>
    /// Gets the underlying error collection.
    /// Use DisposeErrors() to return pooled arrays to the pool when done.
    /// </summary>
    internal ErrorCollection ErrorCollection => _errors;

    /// <summary>
    /// Gets whether the errors have already been returned to the pool, in which
    /// case reading <see cref="Errors"/> or <see cref="ErrorCount"/> throws.
    /// </summary>
    /// <remarks>
    /// Public because a caller can hold a result whose errors were released by
    /// code it never wrote, for instance a copy of the same struct. Anything
    /// rendering a failure needs to be able to ask before it reads.
    /// </remarks>
    public bool ErrorsDisposed => _errors.IsDisposed;

    /// <summary>
    /// Gets the value if successful, or default(T) if failed.
    /// </summary>
    public T? ValueOrDefault => _isSuccess ? _value : default;

    private MultiResult(T value)
    {
        // typeof(T) == typeof(object) is a constant to the JIT wherever it knows
        // T, and one type-handle compare in shared generic code. Every result
        // is a struct, so a class instance and null stop at the test for
        // ValueType and pay nothing else. Every result implements IBoxedResult,
        // so a boxed struct that is no result pays for that one test more. The
        // work for a result is in a method of its own so that this constructor
        // stays small enough for the JIT to inline into callers on other types.
        if (typeof(T) == typeof(object) && value is ValueType and IBoxedResult)
        {
            this = Flatten(value);
            return;
        }

        _value = value;
        _errors = default;
        _isSuccess = true;
    }

    private MultiResult(ErrorCollection errors)
    {
        _value = default!;
        _errors = errors;
        _isSuccess = false;
    }

    /// <summary>
    /// Creates a successful result with the specified value.
    /// </summary>
    /// <remarks>
    /// When <typeparamref name="T"/> is <see cref="object"/> and the value is itself
    /// a result, the value is flattened and not wrapped: a failed result gives a
    /// failure with every error it held, and a successful one gives a success
    /// holding its value. A result is any struct that implements
    /// <see cref="IBoxedResult"/>, which covers <see cref="Result"/>,
    /// <see cref="Result{T}"/>, <see cref="MultiResult"/>,
    /// <see cref="MultiResult{T}"/> and the <c>RichResult</c> types of
    /// Verdict.Rich, whose metadata has no place here and is dropped. Without
    /// this, <c>MultiResult&lt;object&gt; outer = failedInner;</c> compiled to a
    /// success.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <typeparamref name="T"/> is <see cref="object"/> and the value is a
    /// default <see cref="Result"/>, <see cref="Result{T}"/> or <c>RichResult</c>,
    /// or a failure with an empty code and message, whose <c>Error</c> throws.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// <typeparamref name="T"/> is <see cref="object"/> and the value is a failed
    /// <see cref="MultiResult"/> or <see cref="MultiResult{T}"/> whose pooled
    /// errors were already released.
    /// </exception>
    public static MultiResult<T> Success(T value) => new(value);

    // Only reached when T is object, so the casts are no-ops. Peels one layer
    // at a time, outermost first, so that a multi-result under another result,
    // as in Result<MultiResult<int>>, is still found with every error.
    private static MultiResult<T> Flatten(T value)
    {
        object? current = value;

        while (current is ValueType and IBoxedResult layer)
        {
            if (!layer.Succeeded)
            {
                // Detach, as Map and Bind do, so the two results never share a
                // rented array. Forward, so default(MultiResult<T>) passes
                // through as it does there. Any other failure holds one error
                // and goes through the conversion from Result<T>, which reads
                // Error and so throws for a default result as it always has.
                return layer is IBoxedMultiResult multi
                    ? Forward(multi.RawErrors.Detach())
                    : Result<T>.Failure(layer.RawError);
            }

            current = layer.BoxedValue;
        }

        return new((T)current!);
    }

    bool IBoxedResult.Succeeded => _isSuccess;

    object? IBoxedResult.BoxedValue => _value;

    // What a reader that holds one error gets, such as Result<object>: the
    // error ToSingleResult() takes.
    Error IBoxedResult.RawError => _errors.FirstOrDefault();

    ErrorCollection IBoxedMultiResult.RawErrors => _errors;

    /// <summary>
    /// Creates a failed result with a single error.
    /// </summary>
    public static MultiResult<T> Failure(Error error) =>
        new(ErrorCollection.Create(error));

    /// <summary>
    /// Creates a failed result with multiple errors.
    /// </summary>
    public static MultiResult<T> Failure(params Error[] errors) =>
        new(ErrorCollection.RequireErrors(ErrorCollection.Create(errors)));

    /// <summary>
    /// Creates a failed result with an error collection.
    /// </summary>
    public static MultiResult<T> Failure(ErrorCollection errors) =>
        new(ErrorCollection.RequireErrors(errors));

    /// <summary>
    /// Carries an existing failure's errors into a new result without checking
    /// them, so a combinator on <c>default(MultiResult)</c> propagates it as it
    /// always has rather than reporting the caller's empty error list.
    /// </summary>
    internal static MultiResult<T> Forward(ErrorCollection errors) => new(errors);

    /// <summary>
    /// Creates a failed result with the specified error code and message.
    /// </summary>
    public static MultiResult<T> Failure(string code, string message) =>
        new(ErrorCollection.Create(new Error(code, message)));

    /// <summary>
    /// Converts this multi-result to a single-error Result, taking the first error.
    /// </summary>
    public Result<T> ToSingleResult()
    {
        return _isSuccess
            ? Result<T>.Success(_value)
            : Result<T>.Failure(_errors.First());
    }

    /// <summary>
    /// Implicitly converts a value to a successful multi-result.
    /// </summary>
    public static implicit operator MultiResult<T>(T value) => Success(value);

    /// <summary>
    /// Implicitly converts an error to a failed multi-result.
    /// </summary>
    public static implicit operator MultiResult<T>(Error error) => Failure(error);

    /// <summary>
    /// Implicitly converts a Result to a MultiResult.
    /// </summary>
    public static implicit operator MultiResult<T>(Result<T> result)
    {
        return result.IsSuccess
            ? Success(result.Value)
            : Failure(result.Error);
    }

    /// <summary>
    /// Returns a string representation of the result.
    /// </summary>
    /// <remarks>
    /// Reads the disposed flag first and then a count that cannot throw. Reading
    /// <see cref="ErrorCount"/> instead left a window: another struct copy
    /// calling <c>DisposeErrors</c> between the two reads made this throw, which
    /// is the thing it exists to prevent. A ToString that throws breaks the
    /// debugger and the log line in exactly the situation you are trying to
    /// understand.
    /// </remarks>
    public override string ToString() =>
        _isSuccess
            ? $"Success({_value})"
            : _errors.IsDisposed
                ? "Failure(errors released)"
                : $"Failure({_errors.RawCount} error(s))";

    /// <summary>
    /// Deconstructs the result into its components for pattern matching.
    /// </summary>
    public void Deconstruct(out bool isSuccess, out T? value, out ReadOnlySpan<Error> errors)
    {
        isSuccess = _isSuccess;
        value = _isSuccess ? _value : default;
        errors = _isSuccess ? ReadOnlySpan<Error>.Empty : _errors.AsSpan();
    }

    /// <summary>
    /// Disposes the underlying error collection to return pooled arrays to the pool.
    /// Only call this if the result was created with ErrorCollection.Create(IEnumerable) which uses ArrayPool.
    /// IMPORTANT: Do not call this if you have copies of this struct, as they share the same ErrorCollection.
    /// Results produced by a combinator such as Map or Bind own separate storage and are disposed independently.
    /// </summary>
    public void DisposeErrors()
    {
        if (!_isSuccess)
        {
            _errors.Dispose();
        }
    }
}

/// <summary>
/// Represents the result of an operation with no return value that can either succeed or fail with multiple errors.
/// IMPORTANT: If the result contains pooled errors (from Create(IEnumerable)), call DisposeErrors() when done
/// to return the array to the pool. Do not use 'using' statement as structs are copied by value.
/// </summary>
public readonly struct MultiResult : IBoxedResult, IBoxedMultiResult
{
    private readonly ErrorCollection _errors;
    private readonly bool _isSuccess;

    /// <summary>
    /// Gets a value indicating whether the result represents a success.
    /// </summary>
    public bool IsSuccess => _isSuccess;

    /// <summary>
    /// Gets a value indicating whether the result represents a failure.
    /// </summary>
    public bool IsFailure => !_isSuccess;

    /// <summary>
    /// Gets the errors as a read-only span.
    /// </summary>
    public ReadOnlySpan<Error> Errors => _errors.AsSpan();

    /// <summary>
    /// Gets the number of errors.
    /// </summary>
    public int ErrorCount => _errors.Count;

    /// <summary>
    /// Gets the underlying error collection.
    /// Use DisposeErrors() to return pooled arrays to the pool when done.
    /// </summary>
    internal ErrorCollection ErrorCollection => _errors;

    /// <summary>
    /// Gets whether the errors have already been returned to the pool, in which
    /// case reading <see cref="Errors"/> or <see cref="ErrorCount"/> throws.
    /// </summary>
    /// <remarks>
    /// Public because a caller can hold a result whose errors were released by
    /// code it never wrote, for instance a copy of the same struct. Anything
    /// rendering a failure needs to be able to ask before it reads.
    /// </remarks>
    public bool ErrorsDisposed => _errors.IsDisposed;

    private MultiResult(bool isSuccess)
    {
        _errors = default;
        _isSuccess = isSuccess;
    }

    private MultiResult(ErrorCollection errors)
    {
        _errors = errors;
        _isSuccess = false;
    }

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    public static MultiResult Success() => new(true);

    /// <summary>
    /// Creates a failed result with a single error.
    /// </summary>
    public static MultiResult Failure(Error error) =>
        new(ErrorCollection.Create(error));

    /// <summary>
    /// Creates a failed result with multiple errors.
    /// </summary>
    public static MultiResult Failure(params Error[] errors) =>
        new(ErrorCollection.RequireErrors(ErrorCollection.Create(errors)));

    /// <summary>
    /// Creates a failed result with an error collection.
    /// </summary>
    public static MultiResult Failure(ErrorCollection errors) =>
        new(ErrorCollection.RequireErrors(errors));

    /// <summary>
    /// Creates a failed result with the specified error code and message.
    /// </summary>
    public static MultiResult Failure(string code, string message) =>
        new(ErrorCollection.Create(new Error(code, message)));

    /// <summary>
    /// Converts this multi-result to a single-error Result, taking the first error.
    /// </summary>
    public Result ToSingleResult()
    {
        return _isSuccess
            ? Result.Success()
            : Result.Failure(_errors.First());
    }

    /// <summary>
    /// Implicitly converts an error to a failed multi-result.
    /// </summary>
    public static implicit operator MultiResult(Error error) => Failure(error);

    bool IBoxedResult.Succeeded => _isSuccess;

    // A MultiResult carries no value, so flattened it is a success holding null.
    object? IBoxedResult.BoxedValue => null;

    // What a reader that holds one error gets, such as Result<object>: the
    // error ToSingleResult() takes.
    Error IBoxedResult.RawError => _errors.FirstOrDefault();

    ErrorCollection IBoxedMultiResult.RawErrors => _errors;

    /// <summary>
    /// Implicitly converts a Result to a MultiResult.
    /// </summary>
    public static implicit operator MultiResult(Result result)
    {
        return result.IsSuccess
            ? Success()
            : Failure(result.Error);
    }

    /// <summary>
    /// Returns a string representation of the result.
    /// </summary>
    /// <remarks>
    /// Reads the disposed flag first and then a count that cannot throw. Reading
    /// <see cref="ErrorCount"/> instead left a window: another struct copy
    /// calling <c>DisposeErrors</c> between the two reads made this throw, which
    /// is the thing it exists to prevent. A ToString that throws breaks the
    /// debugger and the log line in exactly the situation you are trying to
    /// understand.
    /// </remarks>
    public override string ToString() =>
        _isSuccess
            ? "Success"
            : _errors.IsDisposed
                ? "Failure(errors released)"
                : $"Failure({_errors.RawCount} error(s))";

    /// <summary>
    /// Deconstructs the result into its components for pattern matching.
    /// </summary>
    public void Deconstruct(out bool isSuccess, out ReadOnlySpan<Error> errors)
    {
        isSuccess = _isSuccess;
        errors = _isSuccess ? ReadOnlySpan<Error>.Empty : _errors.AsSpan();
    }

    /// <summary>
    /// Disposes the underlying error collection to return pooled arrays to the pool.
    /// Only call this if the result was created with ErrorCollection.Create(IEnumerable) which uses ArrayPool.
    /// IMPORTANT: Do not call this if you have copies of this struct, as they share the same ErrorCollection.
    /// Results produced by a combinator such as Map or Bind own separate storage and are disposed independently.
    /// </summary>
    public void DisposeErrors()
    {
        if (!_isSuccess)
        {
            _errors.Dispose();
        }
    }
}
