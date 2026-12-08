using System;
using System.Collections.Generic;
using Verdict.Extensions;
using Xunit;

namespace Verdict.Rich.Tests;

/// <summary>
/// Verdict.Rich and Verdict.Extensions do not reference each other, so neither
/// can name the other's result type. Each one still flattens the other's
/// result, through <see cref="IBoxedResult"/> in the core package.
/// </summary>
public class CrossPackageFlatteningTests
{
    private static readonly Error NotFound = new("NOT_FOUND", "no such order");
    private static readonly Error TooLong = new("TOO_LONG", "name is too long");

    [Fact]
    public void AFailedMultiResultIsNotWrappedInARichResultOfObject()
    {
        MultiResult<int> inner = MultiResult<int>.Failure(NotFound);

        RichResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
    }

    [Fact]
    public void AMultiResultWithSeveralErrorsGivesARichResultOfObjectItsFirstError()
    {
        // A RichResult<object> holds one error, as a Result<object> does, and
        // takes the one ToSingleResult() takes.
        MultiResult<int> inner = MultiResult<int>.Failure(TooLong, NotFound);

        RichResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(inner.ToSingleResult().Error, outer.Error);
        Assert.Equal(TooLong, outer.Error);
    }

    [Fact]
    public void AMultiResultWhoseErrorsWereReleasedThrowsInARichResultOfObject()
    {
        // More than PoolingThreshold errors from an IEnumerable are rented, and
        // DisposeErrors hands them back. There is nothing left to read.
        var errors = new List<Error>();
        for (var i = 0; i <= ErrorCollection.PoolingThreshold; i++)
        {
            errors.Add(new Error("E" + i, "error " + i));
        }

        MultiResult<int> inner = MultiResult<int>.Failure(ErrorCollection.Create(errors));
        inner.DisposeErrors();

        Assert.Throws<ObjectDisposedException>(() => { RichResult<object> outer = inner; });
    }

    [Fact]
    public void ASuccessfulMultiResultGivesARichResultOfObjectItsValue()
    {
        RichResult<object> outer = MultiResult<int>.Success(42);

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void AMultiResultInsideARichResultKeepsTheRichMessages()
    {
        var nested = RichResult<MultiResult<int>>.Success(MultiResult<int>.Failure(NotFound)).WithSuccess("outer");

        RichResult<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(NotFound, outer.Error);
        Assert.Equal("outer", Assert.Single(outer.Successes).Message);
    }

    [Fact]
    public void AFailedRichResultIsNotWrappedInAMultiResultOfObject()
    {
        RichResult<int> inner = RichResult<int>.Failure(NotFound).WithErrorMetadata("orderId", 7);

        MultiResult<object> outer = inner;

        Assert.True(outer.IsFailure);
        Assert.Equal(new[] { NotFound }, outer.Errors.ToArray());
    }

    [Fact]
    public void ASuccessfulRichResultGivesAMultiResultOfObjectItsValue()
    {
        MultiResult<object> outer = RichResult<int>.Success(42).WithSuccess("loaded");

        Assert.True(outer.IsSuccess);
        Assert.Equal(42, outer.Value);
    }

    [Fact]
    public void ANonGenericRichResultIsFlattenedIntoAMultiResultOfObject()
    {
        MultiResult<object> failed = RichResult.Failure(NotFound);
        MultiResult<object> succeeded = RichResult.Success();

        Assert.True(failed.IsFailure);
        Assert.Equal(new[] { NotFound }, failed.Errors.ToArray());
        Assert.True(succeeded.IsSuccess);
        Assert.Null(succeeded.Value);
    }

    [Fact]
    public void AMultiResultInsideARichResultKeepsEveryErrorInAMultiResultOfObject()
    {
        var nested = RichResult<MultiResult<int>>.Success(MultiResult<int>.Failure(NotFound, TooLong));

        MultiResult<object> outer = nested;

        Assert.True(outer.IsFailure);
        Assert.Equal(new[] { NotFound, TooLong }, outer.Errors.ToArray());
    }

    [Fact]
    public void ARichResultInsideAMultiResultIsFlattened()
    {
        var nested = MultiResult<RichResult<int>>.Success(RichResult<int>.Failure(NotFound));

        MultiResult<object> toMulti = nested;
        RichResult<object> toRich = nested;

        Assert.True(toMulti.IsFailure);
        Assert.Equal(new[] { NotFound }, toMulti.Errors.ToArray());
        Assert.True(toRich.IsFailure);
        Assert.Equal(NotFound, toRich.Error);
    }

    [Fact]
    public void ADefaultRichResultThrowsInAMultiResultOfObjectAsADefaultResultDoes()
    {
        // The conversion from Result<T> to MultiResult<T> reads Error, which
        // throws for a default result. A default rich result holds one.
        Assert.Throws<InvalidOperationException>(() => { MultiResult<object> outer = default(RichResult<int>); });
    }
}
