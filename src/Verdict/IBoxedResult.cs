using System.ComponentModel;

namespace Verdict;

/// <summary>
/// For the Verdict packages. Implemented by every result struct in them:
/// <see cref="Result"/> and <see cref="Result{T}"/> here, <c>RichResult</c> and
/// <c>RichResult&lt;T&gt;</c> in Verdict.Rich, <c>MultiResult</c> and
/// <c>MultiResult&lt;T&gt;</c> in Verdict.Extensions.
/// <see cref="Result{T}.Success(T)"/> looks for it on a boxed value when
/// <c>T</c> is <see cref="object"/>, so a result handed to a
/// <c>Result&lt;object&gt;</c> is flattened and not wrapped in a success.
/// <c>RichResult&lt;object&gt;</c> and <c>MultiResult&lt;object&gt;</c> do the same.
/// </summary>
/// <remarks>
/// <para>
/// Public so that one Verdict package can flatten a result type from a package
/// it has no reference to. Verdict.Rich and Verdict.Extensions do not know each
/// other, and this package knows neither. It is an interface so the test is one
/// <c>is</c> on a value that is already boxed, with no reflection, which keeps
/// it trim and AOT safe.
/// </para>
/// <para>
/// Implementing it in your own code is not supported. The packages trust what
/// an implementation reports, and members can be added in a later version.
/// </para>
/// <para>
/// The members read one layer of a result and are implemented explicitly.
/// Reading them boxes the struct, so ordinary code should use the result's own
/// <c>IsSuccess</c>, <c>Value</c> and <c>Error</c>.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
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
    /// The stored error of a failure. It is not validated, so
    /// <c>default(Result&lt;T&gt;)</c> is carried over as the invalid failure it
    /// is. A <c>MultiResult</c> gives its first error, as <c>ToSingleResult()</c>
    /// does, and a default <see cref="Error"/> when it holds none. Not read for
    /// a success.
    /// </summary>
    /// <exception cref="System.ObjectDisposedException">
    /// The result is a <c>MultiResult</c> whose pooled errors were already
    /// released.
    /// </exception>
    Error RawError { get; }
}
