namespace Verdict;

/// <summary>
/// What <see cref="Result{T}.Success(T)"/> reads from a boxed <see cref="Result"/>
/// or <see cref="Result{T}"/> when <c>T</c> is <see cref="object"/>, so the result
/// is flattened and not wrapped in a success.
/// </summary>
/// <remarks>
/// Internal on purpose. It is an interface so the test is one <c>is</c> on a value
/// that is already boxed, with no reflection, which keeps it trim and AOT safe.
/// </remarks>
internal interface IBoxedResult
{
    /// <summary>Whether the boxed result is a success.</summary>
    bool Succeeded { get; }

    /// <summary>The success value, boxed. Null for a result that carries none.</summary>
    object? BoxedValue { get; }

    /// <summary>
    /// The stored error, unchecked, so <c>default(Result&lt;T&gt;)</c> is carried
    /// over as the invalid failure it is and does not throw here.
    /// </summary>
    Error RawError { get; }
}
