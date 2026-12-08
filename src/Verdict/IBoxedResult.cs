namespace Verdict;

/// <summary>
/// Implemented by every result struct in the Verdict packages: <see cref="Result"/>
/// and <see cref="Result{T}"/> here, <c>RichResult</c> and <c>RichResult&lt;T&gt;</c>
/// in Verdict.Rich, <c>MultiResult</c> and <c>MultiResult&lt;T&gt;</c> in
/// Verdict.Extensions. <see cref="Result{T}.Success(T)"/> looks for it on a boxed
/// value when <c>T</c> is <see cref="object"/>, so a result handed to a
/// <c>Result&lt;object&gt;</c> is flattened and not wrapped in a success.
/// <c>RichResult&lt;object&gt;</c> and <c>MultiResult&lt;object&gt;</c> do the same.
/// </summary>
/// <remarks>
/// <para>
/// Public so that one package can flatten a result type from a package it has
/// no reference to. Verdict.Rich and Verdict.Extensions do not know each other,
/// and this package knows neither. It is an interface so the test is one
/// <c>is</c> on a value that is already boxed, with no reflection, which keeps
/// it trim and AOT safe.
/// </para>
/// <para>
/// The members read one layer of a result and are implemented explicitly.
/// Reading them boxes the struct, so ordinary code should use the result's own
/// <c>IsSuccess</c>, <c>Value</c> and <c>Error</c>.
/// </para>
/// <para>
/// A struct of your own that implements this is flattened the same way. A class
/// is not: the check rules out a class instance first, because that is the
/// cheaper test and every value that is no result has to pay for it.
/// </para>
/// </remarks>
public interface IBoxedResult
{
    /// <summary>Whether the result is a success.</summary>
    bool Succeeded { get; }

    /// <summary>
    /// The success value, boxed. Null for a result type that carries none. The
    /// value can be a result itself, when one was nested by type as in
    /// <c>Result&lt;Result&lt;int&gt;&gt;</c>, and the reader flattens that next.
    /// Not read for a failure.
    /// </summary>
    object? BoxedValue { get; }

    /// <summary>
    /// The stored error of a failure, unchecked, so <c>default(Result&lt;T&gt;)</c>
    /// is carried over as the invalid failure it is and does not throw here.
    /// Not read for a success.
    /// </summary>
    /// <exception cref="System.ArgumentException">
    /// The result holds several errors, as a <c>MultiResult</c> can. One
    /// <see cref="Error"/> cannot carry them, and taking the first in silence
    /// would drop the rest.
    /// </exception>
    Error RawError { get; }
}
