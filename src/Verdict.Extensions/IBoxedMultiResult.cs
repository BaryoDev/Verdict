namespace Verdict.Extensions;

/// <summary>
/// What <see cref="MultiResult{T}.Success(T)"/> reads from a boxed
/// <see cref="MultiResult"/> or <see cref="MultiResult{T}"/> when <c>T</c> is
/// <see cref="object"/>, so the result is flattened with every error and not
/// wrapped in a success.
/// </summary>
/// <remarks>
/// Internal on purpose, and an interface so the test is one <c>is</c> on a value
/// that is already boxed, with no reflection.
/// </remarks>
internal interface IBoxedMultiResult
{
    /// <summary>Whether the boxed result is a success.</summary>
    bool Succeeded { get; }

    /// <summary>The success value, boxed. Null for a result that carries none.</summary>
    object? BoxedValue { get; }

    /// <summary>The stored errors, unchecked.</summary>
    ErrorCollection RawErrors { get; }
}
