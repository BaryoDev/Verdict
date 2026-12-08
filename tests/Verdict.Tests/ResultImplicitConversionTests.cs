using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Verdict.Tests;

/// <summary>
/// A result handed to <c>Result&lt;object&gt;</c> used to be boxed and wrapped in a
/// success, because the compiler picks the conversion from <c>T</c>. A failed
/// lookup then read as a success, and an endpoint took the success path with
/// the failed result as its body.
/// </summary>
public class ResultImplicitConversionTests
{
    private static readonly Error NotFound = new("NOT_FOUND", "no such order");

    // Prevents the JIT from eliding work whose result is never observed.
    private static volatile object? _sink;

    [Fact]
    public void AFailedResultIsNotWrappedInASuccess()
    {
        Result<int> inner = Result<int>.Failure(NotFound);

        Result<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void TheErrorKeepsItsException()
    {
        var cause = new InvalidOperationException("boom");
        Result<string> inner = Result<string>.Failure(new Error("DB", "query failed", cause));

        Result<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Same(cause, outer.Error.Exception);
    }

    [Fact]
    public void ASuccessfulResultGivesItsValueAndNotItself()
    {
        Result<object> fromInt = Result<int>.Success(42);
        Result<object> fromString = Result<string>.Success("ready");

        Assert.True(fromInt.IsSuccess);
        Assert.Equal(42, fromInt.Value);
        Assert.Equal("ready", fromString.Value);
    }

    [Fact]
    public void SuccessWrittenOutByHandIsTheSameConversion()
    {
        Result<int> inner = Result<int>.Failure(NotFound);

        var outer = Result<object>.Success(inner);

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ANonGenericFailureIsNotWrapped()
    {
        Result<object> outer = Result.Failure("X", "y");

        Assert.True(outer.IsFailure);
        Assert.Equal("X", outer.Error.Code);
    }

    [Fact]
    public void ANonGenericSuccessBecomesASuccessWithNoValue()
    {
        // Result<object>.Success(null) is a legal success, and a Result has no
        // value to carry, so there is nothing to lose.
        Result<object> outer = Result.Success();

        Assert.True(outer.IsSuccess);
        Assert.Null(outer.Value);
    }

    [Fact]
    public void AResultOfObjectInsideAResultOfObjectIsFlattened()
    {
        var inner = Result<object>.Failure(NotFound);

        var outer = Result<object>.Success(inner);

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void AResultAlreadyBoxedAsObjectIsFlattened()
    {
        object boxed = Result<int>.Failure(NotFound);

        Result<object> outer = boxed;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ANullableResultHoldingAFailureIsFlattened()
    {
        Result<int>? inner = Result<int>.Failure(NotFound);

        Result<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ANullableResultHoldingNothingIsAnOrdinaryNull()
    {
        // No result was handed over, only a null, so this is the plain
        // conversion from a null object. Unchanged.
        Result<int>? inner = null;

        Result<object?> outer = inner;

        Assert.True(outer.IsSuccess);
        Assert.Null(outer.Value);
    }

    [Fact]
    public void AResultNestedByTypeIsFlattenedAllTheWayDown()
    {
        var nested = Result<Result<int>>.Success(Result<int>.Failure(NotFound));

        Result<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ADeepChainOfNestedResultsIsFlattenedWithoutOverflowingTheStack()
    {
        // Result<ValueType> is not checked, so a loop can nest a boxed result
        // as deep as it likes. Flattening used to call itself once per layer,
        // and near 26,000 layers that ended the process with a stack overflow.
        const int Depth = 100_000;
        ValueType failed = Result<int>.Failure(NotFound);
        ValueType succeeded = Result<int>.Success(42);

        for (var i = 0; i < Depth; i++)
        {
            failed = Result<ValueType>.Success(failed);
            succeeded = Result<ValueType>.Success(succeeded);
        }

        Result<object> fromFailed = failed;
        Result<object> fromSucceeded = succeeded;

        Assert.True(fromFailed.IsFailure);
        Assert.Equal(NotFound, fromFailed.Error);
        Assert.True(fromSucceeded.IsSuccess);
        Assert.Equal(42, fromSucceeded.Value);
    }

    [Fact]
    public async Task AnAsyncMethodReturningAnInnerResultKeepsTheFailure()
    {
        var outer = await HandleAsync();

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);

        static async Task<Result<object>> HandleAsync() => await GetOrderAsync();
        static Task<Result<int>> GetOrderAsync() => Task.FromResult(Result<int>.Failure(NotFound));
    }

    [Fact]
    public void DynamicIsObjectAtRunTime()
    {
        Result<int> inner = Result<int>.Failure(NotFound);

        Result<dynamic> typedDynamic = inner;
        dynamic late = inner;
        Result<object> fromLateBound = late;

        Assert.True(typedDynamic.IsFailure);
        Assert.True(fromLateBound.IsFailure);
        Assert.Equal(NotFound, fromLateBound.Error);
    }

    [Fact]
    public void ADefaultResultStaysTheInvalidFailureItWas()
    {
        // default(Result<int>) is a failure whose Error throws. Flattened, it is
        // exactly that again, and no longer a success.
        Result<object> outer = default(Result<int>);

        Assert.True(outer.IsFailure);
        Assert.Throws<InvalidOperationException>(() => outer.Error);
    }

    [Fact]
    public void ACollectionOfResultsIsAnOrdinaryValue()
    {
        var list = new List<Result<int>> { Result<int>.Failure(NotFound) };

        Result<object> outer = list;

        Assert.True(outer.IsSuccess);
        Assert.Same(list, outer.Value);
    }

    [Fact]
    public void ATypeThatOnlyLooksLikeAResultIsLeftAlone()
    {
        var lookalike = new Lookalike();

        Result<object> outer = lookalike;

        Assert.True(outer.IsSuccess);
        Assert.Same(lookalike, outer.Value);
    }

    [Fact]
    public void AStructThatImplementsTheInterfaceIsFlattened()
    {
        // IBoxedResult is public so that a Verdict package can flatten a result
        // type it has no reference to. This struct stands in for such a type.
        // Implementing the interface outside the Verdict packages is not
        // supported.
        Result<object> failed = new Outcome(NotFound);
        Result<object> succeeded = new Outcome("ready");

        Assert.True(failed.IsFailure);
        Assert.Equal(NotFound, failed.Error);
        Assert.True(succeeded.IsSuccess);
        Assert.Equal("ready", succeeded.Value);
    }

    [Fact]
    public void AClassThatImplementsTheInterfaceIsLeftAlone()
    {
        // The check rules out a class instance before it looks for the
        // interface, so only a struct is flattened.
        var carrier = new ClassOutcome();

        Result<object> outer = carrier;

        Assert.True(outer.IsSuccess);
        Assert.Same(carrier, outer.Value);
    }

    [Fact]
    public void TheInterfaceReadsOneLayerOfAResult()
    {
        IBoxedResult failed = Result<int>.Failure(NotFound);
        IBoxedResult succeeded = Result<int>.Success(42);
        IBoxedResult empty = Result.Success();
        IBoxedResult invalid = default(Result<int>);

        Assert.False(failed.Succeeded);
        Assert.Equal(NotFound, failed.RawError);
        Assert.True(succeeded.Succeeded);
        Assert.Equal(42, succeeded.BoxedValue);
        Assert.True(empty.Succeeded);
        Assert.Null(empty.BoxedValue);
        Assert.False(invalid.Succeeded);
        Assert.Equal(default, invalid.RawError);
    }

    [Fact]
    public void OrdinaryValuesAreUntouched()
    {
        Result<object> text = "ready";
        Result<object> number = 42;
        var nothing = Result<object>.Success(null!);

        Assert.Equal("ready", text.Value);
        Assert.Equal(42, number.Value);
        Assert.True(nothing.IsSuccess);
        Assert.Null(nothing.Value);
    }

    [Fact]
    public void ATypedNestingIsStillAllowed()
    {
        // Only T = object is checked. Naming the inner result in the type is a
        // decision, not an accident.
        var nested = Result<Result<int>>.Success(Result<int>.Failure(NotFound));

        Assert.True(nested.IsSuccess);
        Assert.True(nested.Value.IsFailure);
    }

    [Fact]
    public void OnlyObjectIsChecked()
    {
        // The compiler also accepts a result for Result<ValueType>, by boxing.
        // The check is for T = object alone, so this one still wraps.
        // The same goes for Result<IBoxedResult>.
        Result<ValueType> outer = Result<int>.Failure(NotFound);
        Result<IBoxedResult> throughTheInterface = Result<int>.Failure(NotFound);

        Assert.True(outer.IsSuccess);
        Assert.IsType<Result<int>>(outer.Value);
        Assert.True(throughTheInterface.IsSuccess);
        Assert.IsType<Result<int>>(throughTheInterface.Value);
    }

    [Fact]
    public void AnOrdinaryObjectStillAllocatesNothing()
    {
        var payload = new Lookalike();

        // Warm up so the JIT and any lazy runtime initialisation are out of the way.
        for (var i = 0; i < 100; i++)
        {
            Wrap(payload);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 1_000; i++)
        {
            Wrap(payload);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        static void Wrap(object value)
        {
            var explicitCall = Result<object>.Success(value);
            Result<object> converted = value;
            _sink = explicitCall.IsSuccess && converted.IsSuccess ? null : _sink;
        }
    }

    private sealed class Lookalike
    {
        public bool IsSuccess => false;

        public bool IsFailure => true;

        public Error Error => NotFound;
    }

    private readonly struct Outcome : IBoxedResult
    {
        private readonly object? _value;
        private readonly Error _error;
        private readonly bool _succeeded;

        public Outcome(object value)
        {
            _value = value;
            _error = default;
            _succeeded = true;
        }

        public Outcome(Error error)
        {
            _value = null;
            _error = error;
            _succeeded = false;
        }

        bool IBoxedResult.Succeeded => _succeeded;

        object? IBoxedResult.BoxedValue => _value;

        Error IBoxedResult.RawError => _error;
    }

    private sealed class ClassOutcome : IBoxedResult
    {
        public bool Succeeded => false;

        public object? BoxedValue => null;

        public Error RawError => NotFound;
    }
}
