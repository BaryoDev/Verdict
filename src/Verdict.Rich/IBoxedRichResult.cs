using System.Collections.Immutable;

namespace Verdict.Rich;

/// <summary>
/// The metadata <see cref="RichResult{T}.Success(T)"/> reads from a boxed
/// <see cref="RichResult"/> or <see cref="RichResult{T}"/> when <c>T</c> is
/// <see cref="object"/>, so a rich result is flattened with its metadata. The
/// state and the value come from <see cref="IBoxedResult"/>, which every result
/// implements.
/// </summary>
/// <remarks>
/// Internal on purpose: the metadata only has a place in another rich result.
/// </remarks>
internal interface IBoxedRichResult
{
    /// <summary>The stored success messages, or null when there are none.</summary>
    ImmutableList<SuccessInfo>? RawSuccesses { get; }

    /// <summary>The stored error metadata, or null when there is none.</summary>
    ImmutableDictionary<string, object>? RawErrorMetadata { get; }
}
