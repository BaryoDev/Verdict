using System;
using System.Collections.Generic;

namespace Verdict;

/// <summary>
/// Represents the result of an operation that can either succeed with a value or fail with an error.
/// Implemented as a readonly struct so the success path allocates nothing.
/// <para>
/// Immutable once created and safe to read from multiple threads. Reassigning a
/// shared field concurrently is NOT safe: the struct exceeds pointer size, so a
/// reader can observe a partially written value. Guard mutable shared slots.
/// </para>
/// </summary>
/// <typeparam name="T">The type of the success value.</typeparam>
public readonly struct Result<T> : IEquatable<Result<T>>, IBoxedResult
{
    private readonly T _value;
    private readonly Error _error;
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
                throw new InvalidOperationException(
                    $"Cannot access Value on a failed result. Error: [{_error.Code}] {_error.Message}");
            }
            return _value;
        }
    }

    /// <summary>
    /// Gets the error.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when accessing Error on a successful result.</exception>
    public Error Error
    {
        get
        {
            if (_isSuccess)
            {
                throw new InvalidOperationException("Cannot access Error on a successful result.");
            }

            // default(Result<T>) never ran a constructor, so its error is
            // default(Error), whose Code is null. An Error that was constructed
            // never has a null Code, because the constructor stores an empty
            // string for one. The test used to be "empty code and empty
            // message", which also caught Failure("", ""): a failure the
            // caller built on purpose, refused on every read.
            if (_error.Code is null)
            {
                throw new InvalidOperationException(
                    "Result is in invalid state (likely from default struct initialization). " +
                    "Always use Result<T>.Success() or Result<T>.Failure() to create results.");
            }

            return _error;
        }
    }

    /// <summary>
    /// Gets the value if successful, or default(T) if failed.
    /// </summary>
    public T? ValueOrDefault => _isSuccess ? _value : default;

    /// <summary>
    /// Gets the value if successful, or the specified fallback value if failed.
    /// </summary>
    public T ValueOr(T fallback) => _isSuccess ? _value : fallback;

    /// <summary>
    /// Gets the value if successful, or the result of the fallback factory if failed.
    /// </summary>
    public T ValueOr(Func<Error, T> fallbackFactory)
    {
        if (fallbackFactory == null) throw new ArgumentNullException(nameof(fallbackFactory));
        return _isSuccess ? _value : fallbackFactory(_error);
    }

    private Result(T value)
    {
        // typeof(T) == typeof(object) is a constant to the JIT wherever it knows
        // T, so Result<int> and Result<string> compile to what they did before.
        // Shared generic code pays one type-handle compare. Only T = object
        // reaches the type tests, on a value that is already boxed. Every
        // result is a struct, so the test for ValueType, which is the cheaper
        // one, rules out a class instance before the interface is looked for.
        // The interface is public, so this also takes a RichResult or a
        // MultiResult, which this package cannot name. Nothing on this path
        // throws for a failure that still has its errors, so Try<object> and
        // an async method get the failure and not an exception.
        if (typeof(T) == typeof(object) && value is ValueType && value is IBoxedResult inner)
        {
            this = Flatten(inner);
            return;
        }

        _value = value;
        _error = default;
        _isSuccess = true;
    }

    private Result(Error error)
    {
        // Safe to use default! because _isSuccess=false guarantees Value property will never be accessed
        // The Value getter throws InvalidOperationException when IsFailure is true
        _value = default!;
        _error = error;
        _isSuccess = false;
    }

    /// <summary>
    /// Creates a successful result with the specified value.
    /// </summary>
    /// <remarks>
    /// When <typeparamref name="T"/> is <see cref="object"/> and the value is itself
    /// a result, the value is flattened and not wrapped: a failed result gives a
    /// failure with the same error, and a successful one gives a success holding
    /// its value (null for a <see cref="Result"/>, which has none). A result is
    /// any struct that implements <see cref="IBoxedResult"/>: a
    /// <see cref="Result"/>, a <see cref="Result{T}"/>, and the <c>RichResult</c>
    /// and <c>MultiResult</c> types of the other packages. Without this,
    /// <c>Result&lt;object&gt; outer = failedInner;</c> compiled to a success,
    /// because the compiler boxes the inner result and picks the conversion from
    /// <typeparamref name="T"/>. Name the inner type, as in
    /// <c>Result&lt;Result&lt;int&gt;&gt;</c>, to nest on purpose.
    /// <para>
    /// A <c>RichResult</c> loses its success messages and error metadata here, as
    /// it does in its conversion to <see cref="Result{T}"/>. A failed
    /// <c>MultiResult</c> gives a failure with its first error, as
    /// <c>ToSingleResult()</c> does. Assign it to a
    /// <c>MultiResult&lt;object&gt;</c> to keep them all.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">
    /// <typeparamref name="T"/> is <see cref="object"/> and the value is a failed
    /// <c>MultiResult</c> whose pooled errors were already released.
    /// </exception>
    public static Result<T> Success(T value) => new(value);

    // Only reached when T is object, so the cast is a no-op. Peels one layer
    // at a time, so a result nested by type, Result<Result<int>>, is flattened
    // all the way down. A loop and not a call back into Success, because that
    // took one stack frame per layer and a chain built in a loop, which
    // Result<ValueType> allows, overflowed the stack.
    private static Result<T> Flatten(IBoxedResult inner)
    {
        while (true)
        {
            if (!inner.Succeeded)
            {
                return new(inner.RawError);
            }

            var value = inner.BoxedValue;

            if (value is ValueType && value is IBoxedResult next)
            {
                inner = next;
                continue;
            }

            // No result is left, so the constructor stores this as it is.
            return new((T)value!);
        }
    }

    bool IBoxedResult.Succeeded => _isSuccess;

    object? IBoxedResult.BoxedValue => _value;

    Error IBoxedResult.RawError => _error;

    /// <summary>
    /// Creates a failed result with the specified error.
    /// </summary>
    public static Result<T> Failure(Error error) => new(error);

    /// <summary>
    /// Creates a failed result with the specified error code and message.
    /// </summary>
    public static Result<T> Failure(string code, string message) =>
        new(new Error(code, message));

    /// <summary>
    /// Implicitly converts a value to a successful result.
    /// </summary>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>
    /// Implicitly converts an error to a failed result.
    /// </summary>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <summary>
    /// Returns a string representation of the result.
    /// </summary>
    public override string ToString() =>
        _isSuccess
            ? $"Success({_value})"
            : $"Failure([{_error.Code}] {_error.Message})";

    /// <summary>
    /// Determines whether this result equals another.
    /// Successes compare by value, failures compare by error.
    /// </summary>
    public bool Equals(Result<T> other)
    {
        if (_isSuccess != other._isSuccess)
        {
            return false;
        }

        return _isSuccess
            ? EqualityComparer<T>.Default.Equals(_value, other._value)
            : _error.Equals(other._error);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Result<T> other && Equals(other);

    /// <summary>
    /// Returns a hash code for this result.
    /// </summary>
    public override int GetHashCode()
    {
        // Implemented by hand rather than with System.HashCode, which is not
        // available on netstandard2.0 without an extra dependency.
        unchecked
        {
            var hash = _isSuccess ? 17 : 23;
            hash = (hash * 31) + (_isSuccess
                ? (_value is null ? 0 : EqualityComparer<T>.Default.GetHashCode(_value))
                : _error.GetHashCode());
            return hash;
        }
    }

    /// <summary>
    /// Determines whether two results are equal.
    /// </summary>
    public static bool operator ==(Result<T> left, Result<T> right) => left.Equals(right);

    /// <summary>
    /// Determines whether two results are not equal.
    /// </summary>
    public static bool operator !=(Result<T> left, Result<T> right) => !left.Equals(right);

    /// <summary>
    /// Deconstructs the result into its components for pattern matching.
    /// </summary>
    public void Deconstruct(out bool isSuccess, out T? value, out Error error)
    {
        isSuccess = _isSuccess;
        value = _isSuccess ? _value : default;
        error = _isSuccess ? default : _error;
    }
}
