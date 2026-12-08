namespace Verdict.Extensions;

/// <summary>
/// The errors <see cref="MultiResult{T}.Success(T)"/> reads from a boxed
/// <see cref="MultiResult"/> or <see cref="MultiResult{T}"/> when <c>T</c> is
/// <see cref="object"/>, so a multi-result is flattened with every error. The
/// state and the value come from <see cref="IBoxedResult"/>, which every result
/// implements and which can carry one error only.
/// </summary>
/// <remarks>
/// Internal on purpose: several errors only have a place in another multi-result.
/// </remarks>
internal interface IBoxedMultiResult
{
    /// <summary>The stored errors, unchecked.</summary>
    ErrorCollection RawErrors { get; }
}
