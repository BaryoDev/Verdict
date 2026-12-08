using System.Collections.Immutable;

namespace Verdict.Rich;

/// <summary>
/// What <see cref="RichResult{T}.Success(T)"/> reads from a boxed
/// <see cref="RichResult"/> or <see cref="RichResult{T}"/> when <c>T</c> is
/// <see cref="object"/>, so the result is flattened with its metadata and not
/// wrapped in a success.
/// </summary>
/// <remarks>
/// Internal on purpose, and an interface so the test is one <c>is</c> on a value
/// that is already boxed, with no reflection.
/// </remarks>
internal interface IBoxedRichResult
{
    /// <summary>The wrapped <see cref="Result"/> or <see cref="Result{T}"/>, boxed.</summary>
    object BoxedResult { get; }

    /// <summary>The stored success messages, or null when there are none.</summary>
    ImmutableList<SuccessInfo>? RawSuccesses { get; }

    /// <summary>The stored error metadata, or null when there is none.</summary>
    ImmutableDictionary<string, object>? RawErrorMetadata { get; }
}
