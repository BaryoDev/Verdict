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

    // The core package cannot see a rich result, so Result<object> still wraps
    // one. The tests below start from that wrapped value and convert it to a
    // rich result, which is the first place this package gets to look at it.

    [Fact]
    public void AResultOfObjectCarryingAFailedRichResultIsFlattened()
    {
        Result<object> carrier = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        RichResult<object> outer = carrier;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
    }

    [Fact]
    public void AResultOfObjectCarryingASuccessfulRichResultGivesItsValueAndMessages()
    {
        Result<object> carrier = RichResult<int>.Success(42).WithSuccess("loaded");

        RichResult<object> outer = carrier;

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
        Assert.Equal(new[] { "loaded" }, Messages(outer));
    }

    [Fact]
    public void AsRichFlattensTheCarriedRichResult()
    {
        Result<object> carrier = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        var outer = carrier.AsRich();

        Assert.True(outer.IsFailure);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
    }

    [Fact]
    public void WithSuccessAddsNoMessageToACarriedFailure()
    {
        Result<object> carrier = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        var fromMessage = carrier.WithSuccess("done");
        var fromInfo = carrier.WithSuccess(new SuccessInfo("done"));

        Assert.True(fromMessage.IsFailure);
        Assert.Empty(fromMessage.Successes);
        Assert.Equal(7, fromMessage.ErrorMetadata["orderId"]);
        Assert.True(fromInfo.IsFailure);
        Assert.Empty(fromInfo.Successes);
    }

    [Fact]
    public void WithSuccessAddsItsMessageAfterTheCarriedOnes()
    {
        Result<object> carrier = RichResult<int>.Success(42).WithSuccess("loaded");

        var outer = carrier.WithSuccess("priced");

        Assert.Equal(42, outer.Value);
        Assert.Equal(new[] { "loaded", "priced" }, Messages(outer));
    }

    [Fact]
    public void WithErrorMetadataAddsToACarriedFailure()
    {
        Result<object> carrier = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        var outer = carrier.WithErrorMetadata("attempt", 2);

        Assert.True(outer.IsFailure);
        Assert.Equal(7, outer.ErrorMetadata["orderId"]);
        Assert.Equal(2, outer.ErrorMetadata["attempt"]);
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
}
