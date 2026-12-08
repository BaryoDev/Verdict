using System;
using System.Collections.Generic;
using Xunit;

namespace Verdict.Rich.Tests;

/// <summary>
/// A result handed to <c>RichResult&lt;object&gt;</c> used to be boxed and wrapped
/// in a success. It is flattened now, and a rich result keeps its metadata.
/// </summary>
public class RichResultImplicitConversionTests
{
    private static readonly Error NotFound = new("NOT_FOUND", "no such order");

    // Prevents the JIT from eliding work whose result is never observed.
    private static volatile object? _sink;

    [Fact]
    public void AFailedResultIsNotWrappedInASuccess()
    {
        Result<int> inner = Result<int>.Failure(NotFound);

        RichResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ASuccessfulResultGivesItsValueAndNotItself()
    {
        RichResult<object> outer = Result<int>.Success(42);

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void ANonGenericResultIsFlattened()
    {
        RichResult<object> failed = Result.Failure(NotFound);
        RichResult<object> succeeded = Result.Success();

        Assert.True(failed.IsFailure);
        Assert.Equal(NotFound, failed.Error);
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);
    }

    [Fact]
    public void AFailedRichResultKeepsItsErrorMetadata()
    {
        RichResult<int> inner = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        RichResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
    }

    [Fact]
    public void ASuccessfulRichResultKeepsItsSuccessMessages()
    {
        RichResult<int> inner = RichResult<int>.Success(42).WithSuccess("loaded").WithSuccess("priced");

        RichResult<object> outer = inner;

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
        Assert.Equal(new[] { "loaded", "priced" }, Messages(outer));
    }

    [Fact]
    public void ANonGenericRichResultIsFlattenedWithItsMetadata()
    {
        RichResult failedInner = RichResult.Failure(NotFound).WithErrorMetadata("orderId", 7);
        RichResult succeededInner = RichResult.Success().WithSuccess("saved");

        RichResult<object> failed = failedInner;
        RichResult<object> succeeded = succeededInner;

        Assert.True(failed.IsFailure);
        Assert.Equal(NotFound, failed.Error);
        Assert.Equal(7, failed.ErrorMetadata["orderId"]);
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);
        Assert.Equal(new[] { "saved" }, Messages(succeeded));
    }

    [Fact]
    public void SuccessWrittenOutByHandIsTheSameConversion()
    {
        RichResult<int> inner = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        var outer = RichResult<object>.Success(inner);

        Assert.True(outer.IsFailure);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
    }

    [Fact]
    public void ARichResultAlreadyBoxedAsObjectIsFlattened()
    {
        object boxed = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        RichResult<object> outer = boxed;

        Assert.True(outer.IsFailure);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
    }

    [Fact]
    public void ARichResultInsideAPlainResultIsFlattened()
    {
        RichResult<int> inner = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);
        var nested = Result<RichResult<int>>.Success(inner);

        RichResult<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
    }

    [Fact]
    public void ARichResultInsideARichResultKeepsBothLayersOfMessages()
    {
        RichResult<int> inner = RichResult<int>.Success(42).WithSuccess("inner");
        RichResult<RichResult<int>> nested = RichResult<RichResult<int>>.Success(inner).WithSuccess("outer");

        RichResult<object> outer = nested;

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
        Assert.Equal(new[] { "outer", "inner" }, Messages(outer));
    }

    [Fact]
    public void AFailedRichResultInsideASuccessfulOneIsAFailure()
    {
        RichResult<int> inner = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);
        RichResult<RichResult<int>> nested = RichResult<RichResult<int>>.Success(inner).WithSuccess("outer");

        RichResult<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
        Assert.Equal(new[] { "outer" }, Messages(outer));
    }

    // A Result<object> holds a value or an error and nothing else. A rich result
    // handed to one is flattened by the core package, through IBoxedResult, and
    // its metadata stops there, as it does in the conversion to Result<T>.

    [Fact]
    public void AFailedRichResultIsNotWrappedInAPlainResultOfObject()
    {
        RichResult<int> inner = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        Result<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ASuccessfulRichResultGivesAPlainResultOfObjectItsValue()
    {
        RichResult<int> inner = RichResult<int>.Success(42).WithSuccess("loaded");

        Result<object> outer = inner;

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void ANonGenericRichResultIsFlattenedIntoAPlainResultOfObject()
    {
        Result<object> failed = RichResult.Failure(NotFound).WithErrorMetadata("orderId", 7);
        Result<object> succeeded = RichResult.Success().WithSuccess("saved");

        Assert.True(failed.IsFailure);
        Assert.Equal(NotFound, failed.Error);
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);
    }

    [Fact]
    public void ARichResultBoxedAsObjectIsFlattenedIntoAPlainResultOfObject()
    {
        object boxed = RichResult<int>.Failure(NotFound);

        var outer = Result<object>.Success(boxed);

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ARichResultInsideAPlainResultIsFlattenedIntoAPlainResultOfObject()
    {
        var nested = Result<RichResult<int>>.Success(RichResult<int>.Failure(NotFound));

        Result<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void ADefaultRichResultIsTheSameInvalidFailureInAPlainResultOfObject()
    {
        Result<object> outer = default(RichResult<int>);

        Assert.True(outer.IsFailure);
        Assert.Throws<InvalidOperationException>(() => outer.Error);
    }

    [Fact]
    public void TheMetadataStopsAtAPlainResultOfObject()
    {
        Result<object> failed = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);
        Result<object> succeeded = RichResult<int>.Success(42).WithSuccess("loaded");

        RichResult<object> failedAgain = failed;
        var succeededAgain = succeeded.AsRich();

        Assert.True(failedAgain.IsFailure);
        Assert.Equal(NotFound, failedAgain.Error);
        Assert.Empty(failedAgain.ErrorMetadata);
        Assert.Equal(42, succeededAgain.Value);
        Assert.Empty(succeededAgain.Successes);
    }

    [Fact]
    public void WithSuccessAddsNoMessageToAFlattenedFailure()
    {
        Result<object> failed = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        var fromMessage = failed.WithSuccess("done");
        var fromInfo = failed.WithSuccess(new SuccessInfo("done"));

        Assert.True(fromMessage.IsFailure);
        Assert.Equal(NotFound, fromMessage.Error);
        Assert.Empty(fromMessage.Successes);
        Assert.True(fromInfo.IsFailure);
        Assert.Empty(fromInfo.Successes);
    }

    [Fact]
    public void WithErrorMetadataStartsAgainOnAFlattenedFailure()
    {
        Result<object> failed = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        var outer = failed.WithErrorMetadata("attempt", 2);

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
        Assert.Equal(2, outer.ErrorMetadata["attempt"]);
        Assert.False(outer.ErrorMetadata.ContainsKey("orderId"));
    }

    [Fact]
    public void AResultOfObjectThatCarriesNoResultConvertsAsItAlwaysDid()
    {
        RichResult<object> succeeded = Result<object>.Success("ready");
        RichResult<object> failed = Result<object>.Failure(NotFound);
        RichResult<object> invalid = default(Result<object>);
        RichResult<string> text = Result<string>.Success("ready");

        Assert.Equal("ready", succeeded.Value);
        Assert.Equal(NotFound, failed.Error);
        Assert.True(invalid.IsFailure);
        Assert.Throws<InvalidOperationException>(() => invalid.Error);
        Assert.Equal("ready", text.Value);
    }

    [Fact]
    public void ADefaultRichResultStaysTheInvalidFailureItWas()
    {
        RichResult<object> outer = default(RichResult<int>);

        Assert.True(outer.IsFailure);
        Assert.Throws<InvalidOperationException>(() => outer.Error);
    }

    [Fact]
    public void ACollectionOfResultsIsAnOrdinaryValue()
    {
        var list = new List<RichResult<int>> { RichResult<int>.Failure(NotFound) };

        RichResult<object> outer = list;

        Assert.True(outer.IsSuccess);
        Assert.Same(list, outer.Value);
    }

    [Fact]
    public void ATypeThatOnlyLooksLikeAResultIsLeftAlone()
    {
        var lookalike = new Lookalike();

        RichResult<object> outer = lookalike;

        Assert.True(outer.IsSuccess);
        Assert.Same(lookalike, outer.Value);
    }

    [Fact]
    public void AClassThatImplementsTheInterfaceIsLeftAlone()
    {
        var carrier = new ClassOutcome();

        RichResult<object> direct = carrier;
        RichResult<object> nested = Result<ClassOutcome>.Success(carrier);

        Assert.True(direct.IsSuccess);
        Assert.Same(carrier, direct.Value);
        Assert.True(nested.IsSuccess);
        Assert.Same(carrier, nested.Value);
    }

    [Fact]
    public void OrdinaryValuesAndTheExistingConversionsAreUntouched()
    {
        RichResult<object> text = "ready";
        RichResult<object> fromResultOfObject = Result<object>.Success("ready");
        var nothing = RichResult<object>.Success(null!);

        Assert.Equal("ready", text.Value);
        Assert.Equal("ready", fromResultOfObject.Value);
        Assert.True(nothing.IsSuccess);
        Assert.Null(nothing.Value);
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
            var explicitCall = RichResult<object>.Success(value);
            RichResult<object> converted = value;
            RichResult<object> fromPlain = Result<object>.Success(value);
            _sink = explicitCall.IsSuccess && converted.IsSuccess && fromPlain.IsSuccess ? null : _sink;
        }
    }

    private static string[] Messages(RichResult<object> result)
    {
        var messages = new string[result.Successes.Count];
        for (var i = 0; i < messages.Length; i++)
        {
            messages[i] = result.Successes[i].Message;
        }

        return messages;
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
