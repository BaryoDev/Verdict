using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace Verdict.Rich;

/// <summary>
/// Represents a Result with embedded rich metadata (success messages and error metadata).
/// This is an immutable struct where metadata is stored directly within the struct itself,
/// eliminating the need for external storage and preventing memory leaks.
/// </summary>
/// <typeparam name="T">The type of the success value.</typeparam>
public readonly struct RichResult<T> : IBoxedRichResult
{
    private readonly Result<T> _result;
    private readonly ImmutableList<SuccessInfo>? _successes;
    private readonly ImmutableDictionary<string, object>? _errorMetadata;

    /// <summary>
    /// Gets a value indicating whether the result represents a success.
    /// </summary>
    public bool IsSuccess => _result.IsSuccess;

    /// <summary>
    /// Gets a value indicating whether the result represents a failure.
    /// </summary>
    public bool IsFailure => _result.IsFailure;

    /// <summary>
    /// Gets the success value.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when accessing Value on a failed result.</exception>
    public T Value => _result.Value;

    /// <summary>
    /// Gets the error.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when accessing Error on a successful result.</exception>
    public Error Error => _result.Error;

    /// <summary>
    /// Gets the value if successful, or default(T) if failed.
    /// </summary>
    public T? ValueOrDefault => _result.ValueOrDefault;

    /// <summary>
    /// Gets all success messages attached to this result.
    /// </summary>
    public IReadOnlyList<SuccessInfo> Successes => 
        _successes ?? (IReadOnlyList<SuccessInfo>)ImmutableList<SuccessInfo>.Empty;

    /// <summary>
    /// Gets all error metadata attached to this result.
    /// </summary>
    public IReadOnlyDictionary<string, object> ErrorMetadata => 
        _errorMetadata ?? (IReadOnlyDictionary<string, object>)ImmutableDictionary<string, object>.Empty;

    // Used by Success and by the conversion from Result<T>, the two places a
    // value comes in from outside.
    private RichResult(Result<T> result)
    {
        // Result<T>.Success has already flattened a plain result when T is
        // object. What it cannot see is a rich one, which it leaves as the
        // value. typeof(T) == typeof(object) is a constant to the JIT wherever
        // it knows T, and one type-handle compare in shared generic code. The
        // type test is written here and not inside Flatten so that an ordinary
        // object never pays for the call. ValueOrDefault is null for a failure,
        // and Value would bring its throw into every caller. Every result is a
        // struct, so the cheaper test for ValueType rules out a class instance
        // before the interface is looked for.
        if (typeof(T) == typeof(object) && result.ValueOrDefault is ValueType and IBoxedRichResult)
        {
            this = Flatten(result.ValueOrDefault!);
            return;
        }

        _result = result;
        _successes = null;
        _errorMetadata = null;
    }

    // Stores what it is given. No defaults, so that a call with one argument
    // can only mean the constructor above.
    private RichResult(
        Result<T> result,
        ImmutableList<SuccessInfo>? successes,
        ImmutableDictionary<string, object>? errorMetadata)
    {
        _result = result;
        _successes = successes;
        _errorMetadata = errorMetadata;
    }

    /// <summary>
    /// Creates a successful result with the specified value.
    /// </summary>
    /// <remarks>
    /// When <typeparamref name="T"/> is <see cref="object"/> and the value is itself
    /// a <see cref="Result"/>, <see cref="Result{T}"/>, <see cref="RichResult"/> or
    /// <see cref="RichResult{T}"/>, the value is flattened and not wrapped: a
    /// failed result gives a failure with the same error, a successful one gives
    /// a success holding its value, and a rich result keeps its success messages
    /// and error metadata. Without this,
    /// <c>RichResult&lt;object&gt; outer = failedInner;</c> compiled to a success.
    /// </remarks>
    public static RichResult<T> Success(T value) => 
        new(Result<T>.Success(value));

    // Only reached when T is object, so the casts are no-ops. Peels the rich
    // layers Result<T>.Success cannot see, outermost first, and keeps the
    // metadata of each.
    private static RichResult<T> Flatten(T value)
    {
        object? current = value;
        ImmutableList<SuccessInfo>? successes = null;
        ImmutableDictionary<string, object>? errorMetadata = null;

        while (true)
        {
            if (current is IBoxedRichResult rich)
            {
                successes = successes is null || rich.RawSuccesses is null
                    ? successes ?? rich.RawSuccesses
                    : successes.AddRange(rich.RawSuccesses);
                // Only a failure carries error metadata, and the loop ends at
                // the first failure, so no earlier layer can have set this.
                errorMetadata = rich.RawErrorMetadata;
                current = rich.BoxedResult;
            }

            var result = Result<T>.Success((T)current!);

            if (result.IsSuccess && result.Value is IBoxedRichResult)
            {
                // A rich result nested by type, as in Result<RichResult<int>>.
                current = result.Value;
                continue;
            }

            return new(result, successes, errorMetadata);
        }
    }

    object IBoxedRichResult.BoxedResult => _result;

    ImmutableList<SuccessInfo>? IBoxedRichResult.RawSuccesses => _successes;

    ImmutableDictionary<string, object>? IBoxedRichResult.RawErrorMetadata => _errorMetadata;

    /// <summary>
    /// Creates a failed result with the specified error.
    /// </summary>
    public static RichResult<T> Failure(Error error) => 
        new(Result<T>.Failure(error), null, null);

    /// <summary>
    /// Creates a failed result with the specified error code and message.
    /// </summary>
    public static RichResult<T> Failure(string code, string message) => 
        new(Result<T>.Failure(code, message), null, null);

    /// <summary>
    /// Adds a success message to the result.
    /// Returns a new RichResult with the message added.
    /// </summary>
    public RichResult<T> WithSuccess(string message)
    {
        if (!IsSuccess) return this;
        if (message == null) throw new ArgumentNullException(nameof(message));

        var newSuccesses = _successes == null
            ? ImmutableList.Create(new SuccessInfo(message))
            : _successes.Add(new SuccessInfo(message));

        return new RichResult<T>(_result, newSuccesses, _errorMetadata);
    }

    /// <summary>
    /// Adds a success info with metadata to the result.
    /// Returns a new RichResult with the success info added.
    /// </summary>
    public RichResult<T> WithSuccess(SuccessInfo success)
    {
        if (!IsSuccess) return this;

        var newSuccesses = _successes == null
            ? ImmutableList.Create(success)
            : _successes.Add(success);

        return new RichResult<T>(_result, newSuccesses, _errorMetadata);
    }

    /// <summary>
    /// Adds metadata to the error.
    /// Returns a new RichResult with the metadata added.
    /// </summary>
    public RichResult<T> WithErrorMetadata(string key, object value)
    {
        if (IsSuccess) return this;
        if (key == null) throw new ArgumentNullException(nameof(key));
        if (value == null) throw new ArgumentNullException(nameof(value));

        var newMetadata = _errorMetadata == null
            ? ImmutableDictionary<string, object>.Empty.Add(key, value)
            : _errorMetadata.SetItem(key, value);

        return new RichResult<T>(_result, _successes, newMetadata);
    }

    /// <summary>
    /// Adds multiple metadata entries to the error in one shot.
    /// Used internally for efficient bulk metadata assignment.
    /// </summary>
    internal RichResult<T> WithErrorMetadataBulk(ImmutableDictionary<string, object> metadata)
    {
        if (IsSuccess) return this;

        var newMetadata = _errorMetadata == null
            ? metadata
            : _errorMetadata.SetItems(metadata);

        return new RichResult<T>(_result, _successes, newMetadata);
    }

    /// <summary>
    /// Gets the value if successful, or the specified fallback value if failed.
    /// </summary>
    public T ValueOr(T fallback) => _result.ValueOr(fallback);

    /// <summary>
    /// Gets the value if successful, or the result of the fallback factory if failed.
    /// </summary>
    public T ValueOr(Func<Error, T> fallbackFactory) => _result.ValueOr(fallbackFactory);

    /// <summary>
    /// Implicitly converts a Result to a RichResult.
    /// </summary>
    /// <remarks>
    /// A <c>Result&lt;object&gt;</c> can hold a boxed rich result, because the
    /// core package cannot see this one. That value is flattened here as
    /// <see cref="Success(T)"/> flattens it.
    /// </remarks>
    public static implicit operator RichResult<T>(Result<T> result) => new(result);

    /// <summary>
    /// Implicitly converts a RichResult to a Result (metadata is lost).
    /// </summary>
    public static implicit operator Result<T>(RichResult<T> richResult) => richResult._result;

    /// <summary>
    /// Implicitly converts a value to a successful RichResult.
    /// </summary>
    public static implicit operator RichResult<T>(T value) => Success(value);

    /// <summary>
    /// Implicitly converts an error to a failed RichResult.
    /// </summary>
    public static implicit operator RichResult<T>(Error error) => Failure(error);

    /// <summary>
    /// Returns a string representation of the result.
    /// </summary>
    public override string ToString()
    {
        var baseStr = _result.ToString();
        
        if (IsSuccess && _successes != null && _successes.Count > 0)
        {
            return $"{baseStr} [+{_successes.Count} success messages]";
        }
        
        if (IsFailure && _errorMetadata != null && _errorMetadata.Count > 0)
        {
            return $"{baseStr} [+{_errorMetadata.Count} metadata items]";
        }
        
        return baseStr;
    }

    /// <summary>
    /// Deconstructs the result into its components for pattern matching.
    /// </summary>
    public void Deconstruct(out bool isSuccess, out T? value, out Error error)
    {
        isSuccess = IsSuccess;
        value = IsSuccess ? Value : default;
        error = IsSuccess ? default : Error;
    }
}
