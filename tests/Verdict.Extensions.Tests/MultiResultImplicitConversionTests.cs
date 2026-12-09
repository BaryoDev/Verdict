using System;
using System.Collections.Generic;
using Xunit;

namespace Verdict.Extensions.Tests;

/// <summary>
/// A result handed to <c>MultiResult&lt;object&gt;</c> used to be boxed and wrapped
/// in a success. It is flattened now, and a multi-result keeps every error.
/// </summary>
public class MultiResultImplicitConversionTests
{
    private static readonly Error NotFound = new("NOT_FOUND", "no such order");
    private static readonly Error TooLong = new("TOO_LONG", "name is too long");
    private static readonly Error TooOld = new("TOO_OLD", "date is in the past");

    // Prevents the JIT from eliding work whose result is never observed.
    private static volatile object? _sink;

    [Fact]
    public void AFailedResultIsNotWrappedInASuccess()
    {
        Result<int> inner = Result<int>.Failure(NotFound);

        MultiResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(new[] { NotFound }, outer.Errors.ToArray());
    }

    [Fact]
    public void ASuccessfulResultGivesItsValueAndNotItself()
    {
        MultiResult<object> outer = Result<int>.Success(42);

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void ANonGenericResultIsFlattened()
    {
        MultiResult<object> failed = Result.Failure(NotFound);
        MultiResult<object> succeeded = Result.Success();

        Assert.True(failed.IsFailure);
        Assert.Equal(new[] { NotFound }, failed.Errors.ToArray());
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);
    }

    [Fact]
    public void AFailedMultiResultKeepsEveryError()
    {
        MultiResult<int> inner = MultiResult<int>.Failure(NotFound, TooLong, TooOld);

        MultiResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(new[] { NotFound, TooLong, TooOld }, outer.Errors.ToArray());
    }

    [Fact]
    public void ASuccessfulMultiResultGivesItsValue()
    {
        MultiResult<object> outer = MultiResult<int>.Success(42);

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void ANonGenericMultiResultIsFlattened()
    {
        MultiResult<object> failed = MultiResult.Failure(NotFound, TooLong);
        MultiResult<object> succeeded = MultiResult.Success();

        Assert.True(failed.IsFailure);
        Assert.Equal(new[] { NotFound, TooLong }, failed.Errors.ToArray());
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);
    }

    [Fact]
    public void SuccessWrittenOutByHandIsTheSameConversion()
    {
        MultiResult<int> inner = MultiResult<int>.Failure(NotFound, TooLong);

        var outer = MultiResult<object>.Success(inner);

        Assert.True(outer.IsFailure);
        Assert.Equal(2, outer.ErrorCount);
    }

    [Fact]
    public void AMultiResultAlreadyBoxedAsObjectIsFlattened()
    {
        object boxed = MultiResult<int>.Failure(NotFound, TooLong);

        MultiResult<object> outer = boxed;

        Assert.True(outer.IsFailure);
        Assert.Equal(2, outer.ErrorCount);
    }

    [Fact]
    public void PooledErrorsAreCopiedSoEachResultOwnsItsStorage()
    {
        // More than PoolingThreshold errors from an IEnumerable are rented. The
        // flattened result gets its own copy, as Map and Bind give theirs, so
        // releasing the inner result leaves the outer one readable.
        var errors = new List<Error>();
        for (var i = 0; i <= ErrorCollection.PoolingThreshold; i++)
        {
            errors.Add(new Error("E" + i, "error " + i));
        }

        MultiResult<int> inner = MultiResult<int>.Failure(ErrorCollection.Create(errors));

        MultiResult<object> outer = inner;
        inner.DisposeErrors();

        Assert.True(outer.IsFailure);
        Assert.Equal(errors.ToArray(), outer.Errors.ToArray());
    }

    [Fact]
    public void AMultiResultInsideAPlainResultIsFlattened()
    {
        var nested = Result<MultiResult<int>>.Success(MultiResult<int>.Failure(NotFound, TooLong));

        MultiResult<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(new[] { NotFound, TooLong }, outer.Errors.ToArray());
    }

    [Fact]
    public void APlainResultInsideAMultiResultIsFlattened()
    {
        var nested = MultiResult<Result<int>>.Success(Result<int>.Failure(NotFound));

        MultiResult<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(new[] { NotFound }, outer.Errors.ToArray());
    }

    [Fact]
    public void ADefaultMultiResultIsForwardedAsMapForwardsIt()
    {
        MultiResult<object> outer = default(MultiResult<int>);

        Assert.True(outer.IsFailure);
        Assert.Equal(0, outer.ErrorCount);
    }

    [Fact]
    public void ADefaultResultThrowsAsItDoesForEveryOtherT()
    {
        // MultiResult<int> m = default(Result<int>) has always thrown, because
        // the conversion reads Error. T = object used to answer with a success.
        var sameT = Record.Exception(() => { MultiResult<int> m = default(Result<int>); });
        var toObject = Record.Exception(() => { MultiResult<object> m = default(Result<int>); });

        Assert.IsType<InvalidOperationException>(sameT);
        Assert.IsType<InvalidOperationException>(toObject);
    }

    [Fact]
    public void AFailureWithAnEmptyCodeAndMessageIsCarriedAcross()
    {
        // Error used to take this for a default result, so the conversion
        // threw. It is a failure the caller built, and it converts like one.
        MultiResult<int> sameT = Result<int>.Failure("", "");
        MultiResult<object> toObject = Result<int>.Failure("", "");

        try
        {
            Assert.True(sameT.IsFailure);
            Assert.Equal(new Error("", ""), Assert.Single(sameT.Errors.ToArray()));
            Assert.True(toObject.IsFailure);
            Assert.Equal(new Error("", ""), Assert.Single(toObject.Errors.ToArray()));
        }
        finally
        {
            sameT.DisposeErrors();
            toObject.DisposeErrors();
        }
    }

    [Fact]
    public void AMultiResultWhoseErrorsWereReleasedThrowsAsMapDoes()
    {
        var errors = new List<Error>();
        for (var i = 0; i <= ErrorCollection.PoolingThreshold; i++)
        {
            errors.Add(new Error("E" + i, "error " + i));
        }

        MultiResult<int> inner = MultiResult<int>.Failure(ErrorCollection.Create(errors));
        inner.DisposeErrors();

        // There is nothing left to copy. Map, Bind and Match throw here as well.
        var mapped = Record.Exception(() => inner.Map(x => (object)x));
        var toObject = Record.Exception(() => { MultiResult<object> m = inner; });

        Assert.IsType<ObjectDisposedException>(mapped);
        Assert.IsType<ObjectDisposedException>(toObject);
    }

    [Fact]
    public void TryAndMapToObjectFlattenToo()
    {
        Result<int> failed = Result<int>.Failure(NotFound);

        Result<object> tried = TryExtensions.Try<object>(() => failed);
        MultiResult<object> mapped = MultiResult<int>.Success(1).Map<int, object>(_ => failed);

        Assert.True(tried.IsFailure);
        Assert.Equal(NotFound, tried.Error);
        Assert.True(mapped.IsFailure);
        Assert.Equal(new[] { NotFound }, mapped.Errors.ToArray());
    }

    // A Result<object> holds one error. A multi-result handed to one is
    // flattened by the core package, through IBoxedResult.

    [Fact]
    public void AFailedMultiResultWithOneErrorIsNotWrappedInAPlainResultOfObject()
    {
        MultiResult<int> inner = MultiResult<int>.Failure(NotFound);

        Result<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void AFailedMultiResultWithSeveralErrorsGivesWhatToSingleResultGives()
    {
        // One error or several, the outcome is a failure. A Result<object> holds
        // one error, so it takes the first, as ToSingleResult() does.
        MultiResult<int> inner = MultiResult<int>.Failure(NotFound, TooLong, TooOld);

        Result<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(inner.ToSingleResult().Error, outer.Error);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void TryOfObjectKeepsTheFirstErrorOfAMultiResult()
    {
        // Try catches every exception, so a throw here would come back as
        // UNHANDLED_EXCEPTION and the errors would be gone.
        var one = TryExtensions.Try<object>(() => MultiResult<int>.Failure(NotFound));
        var several = TryExtensions.Try<object>(() => MultiResult<int>.Failure(NotFound, TooLong));

        Assert.True(one.IsFailure);
        Assert.Equal(NotFound, one.Error);
        Assert.True(several.IsFailure);
        Assert.Equal(NotFound, several.Error);
    }

    [Fact]
    public void ASuccessfulMultiResultGivesAPlainResultOfObjectItsValue()
    {
        Result<object> outer = MultiResult<int>.Success(42);

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void ANonGenericMultiResultIsFlattenedIntoAPlainResultOfObject()
    {
        Result<object> failed = MultiResult.Failure(NotFound);
        Result<object> succeeded = MultiResult.Success();

        Assert.True(failed.IsFailure);
        Assert.Equal(NotFound, failed.Error);
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);

        Result<object> several = MultiResult.Failure(TooLong, NotFound);

        Assert.True(several.IsFailure);
        Assert.Equal(TooLong, several.Error);
    }

    [Fact]
    public void AMultiResultBoxedAsObjectIsFlattenedIntoAPlainResultOfObject()
    {
        object boxed = MultiResult<int>.Failure(NotFound);

        var outer = Result<object>.Success(boxed);

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void AMultiResultInsideAPlainResultIsFlattenedIntoAPlainResultOfObject()
    {
        var nested = Result<MultiResult<int>>.Success(MultiResult<int>.Failure(NotFound));

        Result<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ADefaultMultiResultIsAnInvalidFailureInAPlainResultOfObject()
    {
        // No error to carry, so it reads as default(Result<object>) does.
        Result<object> outer = default(MultiResult<int>);

        Assert.True(outer.IsFailure);
        Assert.Throws<InvalidOperationException>(() => outer.Error);
    }

    [Fact]
    public void AMultiResultWhoseErrorsWereReleasedThrowsInAPlainResultOfObject()
    {
        var errors = new List<Error>();
        for (var i = 0; i <= ErrorCollection.PoolingThreshold; i++)
        {
            errors.Add(new Error("E" + i, "error " + i));
        }

        MultiResult<int> inner = MultiResult<int>.Failure(ErrorCollection.Create(errors));
        inner.DisposeErrors();

        Assert.Throws<ObjectDisposedException>(() => { Result<object> outer = inner; });
    }

    [Fact]
    public void AnOrdinaryObjectStillAllocatesNothing()
    {
        var payload = new Lookalike();
        object number = 42;

        // Warm up so the JIT and any lazy runtime initialisation are out of the way.
        for (var i = 0; i < 100; i++)
        {
            Wrap(payload);
            Wrap(number);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 1_000; i++)
        {
            Wrap(payload);
            Wrap(number);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        static void Wrap(object value)
        {
            var explicitCall = MultiResult<object>.Success(value);
            MultiResult<object> converted = value;
            MultiResult<object> fromPlain = Result<object>.Success(value);
            _sink = explicitCall.IsSuccess && converted.IsSuccess && fromPlain.IsSuccess ? null : _sink;
        }
    }

    [Fact]
    public void ACollectionOfResultsIsAnOrdinaryValue()
    {
        var list = new List<MultiResult<int>> { MultiResult<int>.Failure(NotFound) };

        MultiResult<object> outer = list;

        Assert.True(outer.IsSuccess);
        Assert.Same(list, outer.Value);
    }

    [Fact]
    public void ATypeThatOnlyLooksLikeAResultIsLeftAlone()
    {
        var lookalike = new Lookalike();

        MultiResult<object> outer = lookalike;

        Assert.True(outer.IsSuccess);
        Assert.Same(lookalike, outer.Value);
    }

    [Fact]
    public void AClassThatImplementsTheInterfaceIsLeftAlone()
    {
        var carrier = new ClassOutcome();

        MultiResult<object> direct = carrier;
        MultiResult<object> nested = Result<ClassOutcome>.Success(carrier);

        Assert.True(direct.IsSuccess);
        Assert.Same(carrier, direct.Value);
        Assert.True(nested.IsSuccess);
        Assert.Same(carrier, nested.Value);
    }

    [Fact]
    public void OrdinaryValuesAndTheExistingConversionAreUntouched()
    {
        MultiResult<object> text = "ready";
        MultiResult<object> fromResultOfObject = Result<object>.Success("ready");
        var nothing = MultiResult<object>.Success(null!);

        Assert.Equal("ready", text.Value);
        Assert.Equal("ready", fromResultOfObject.Value);
        Assert.True(nothing.IsSuccess);
        Assert.Null(nothing.Value);
    }

    private sealed class Lookalike
    {
        public bool IsSuccess => false;

        public bool IsFailure => true;

        public Error Error => NotFound;
    }

    // Stands in for a class that carries the interface. Every result is a
    // struct, and the check rules out a class instance first.
    private sealed class ClassOutcome : IBoxedResult
    {
        public bool Succeeded => false;

        public object? BoxedValue => null;

        public Error RawError => NotFound;
    }
}
