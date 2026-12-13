using System;
using FluentAssertions;
using Xunit;

namespace Verdict.Tests;

/// <summary>
/// Tests for Result{T} deconstruction and edge cases.
/// </summary>
public class ResultEdgeCaseTests
{
    [Fact]
    public void Deconstruct_Success_ShouldProvideCorrectValues()
    {
        // Arrange
        const int expectedValue = 42;
        var result = Result<int>.Success(expectedValue);

        // Act
        var (isSuccess, value, error) = result;

        // Assert
        isSuccess.Should().BeTrue();
        value.Should().Be(expectedValue);
        error.Should().Be(default(Error));
    }

    [Fact]
    public void Deconstruct_Failure_ShouldProvideCorrectValues()
    {
        // Arrange
        var expectedError = new Error("TEST", "Test error");
        var result = Result<int>.Failure(expectedError);

        // Act
        var (isSuccess, value, error) = result;

        // Assert
        isSuccess.Should().BeFalse();
        value.Should().Be(default(int));
        error.Should().Be(expectedError);
    }

    [Fact]
    public void AFailureWithAnEmptyCodeAndMessageCanBeRead()
    {
        // It was taken for default(Result<int>), so Error threw "invalid
        // state" and with it Map, Bind, Match, ToJson and ToHttpResult.
        var result = Result<int>.Failure("", "");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().BeEmpty();
        result.Error.Message.Should().BeEmpty();
        result.Error.Should().Be(new Error("", ""));
    }

    [Fact]
    public void ANonGenericFailureWithAnEmptyCodeAndMessageCanBeRead()
    {
        var result = Result.Failure("", "");

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(new Error("", ""));
    }

    [Fact]
    public void AnErrorBuiltFromNullsCanBeRead()
    {
        Result<int> result = new Error(null!, null!);

        result.Error.Should().Be(new Error("", ""));
    }

    [Fact]
    public void ADefaultResultIsStillAnInvalidFailure()
    {
        var generic = default(Result<int>);
        var plain = default(Result);

        var fromGeneric = Record.Exception(() => generic.Error);
        var fromPlain = Record.Exception(() => plain.Error);

        fromGeneric.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("invalid state");
        fromPlain.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("invalid state");
    }

    [Fact]
    public void AFailureGivenADefaultErrorIsStillAnInvalidFailure()
    {
        // default(Error) is no error at all, so there is nothing to read.
        var generic = Result<int>.Failure(default(Error));
        var plain = Result.Failure(default(Error));

        Record.Exception(() => generic.Error).Should().BeOfType<InvalidOperationException>();
        Record.Exception(() => plain.Error).Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void Success_WithReferenceType_ShouldStoreReference()
    {
        // Arrange
        var obj = new TestClass { Value = 42 };

        // Act
        var result = Result<TestClass>.Success(obj);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(obj);
        result.Value.Value.Should().Be(42);
    }

    [Fact]
    public void Failure_WithException_ShouldPreserveException()
    {
        // Arrange
        var exception = new InvalidOperationException("Test exception");
        var error = new Error("TEST", "Test error", exception);

        // Act
        var result = Result<int>.Failure(error);

        // Assert
        result.Error.Exception.Should().BeSameAs(exception);
    }

    [Fact]
    public void Result_WithStruct_ShouldWorkCorrectly()
    {
        // Arrange
        var structValue = new TestStruct { X = 10, Y = 20 };

        // Act
        var result = Result<TestStruct>.Success(structValue);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.X.Should().Be(10);
        result.Value.Y.Should().Be(20);
    }

    private class TestClass
    {
        public int Value { get; set; }
    }

    private struct TestStruct
    {
        public int X { get; set; }
        public int Y { get; set; }
    }
}
