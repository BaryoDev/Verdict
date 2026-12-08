using System;
using System.Linq;
using System.Text.Json;
using Verdict.Json;
using Xunit;

namespace Verdict.Json.Tests;

/// <summary>
/// The converters read bytes the process did not write, which is the one place
/// in this library where the input is untrusted by definition.
/// </summary>
/// <remarks>
/// The invariant every case below asserts: a payload either produces a valid
/// <see cref="Result{T}" /> or throws <see cref="JsonException" />, and no
/// success ever carries <c>default(T)</c> unless the payload said so. The
/// success branch used to skip the check the failure branch performed, so a
/// truncated body became a success carrying null.
/// </remarks>
public class UntrustedPayloadTests
{
    private static readonly JsonSerializerOptions Options =
        VerdictJsonExtensions.CreateVerdictJsonOptions();

    [Theory]
    [InlineData("{\"isSuccess\":true}")]
    [InlineData("{\"isSuccess\":true,\"error\":{\"code\":\"E\",\"message\":\"m\"}}")]
    [InlineData("{\"isSuccess\":true,\"unrelated\":1}")]
    public void ASuccessWithNoValueIsRejected(string payload)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result<int>>(payload, Options));
    }

    [Fact]
    public void ASuccessWithNoValueIsRejectedForAReferenceType()
    {
        // The case that mattered most: this used to return IsSuccess=true with a
        // null Value, and the null went on to be dereferenced somewhere else.
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Result<Uri>>("{\"isSuccess\":true}", Options));
    }

    [Fact]
    public void AnExplicitNullValueIsStillAccepted()
    {
        // Different from the property being absent. The payload said null, so the
        // caller asked for a success carrying null and gets one.
        var result = JsonSerializer.Deserialize<Result<string>>(
            "{\"isSuccess\":true,\"value\":null}", Options);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public void AFailureWithNoErrorIsRejected()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Result<int>>("{\"isSuccess\":false}", Options));
    }

    [Fact]
    public void APayloadWithNoIsSuccessIsRejected()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Result<int>>("{\"value\":42}", Options));
    }

    [Theory]
    [InlineData("{\"isSuccess\":true,\"value\":42")]
    [InlineData("{\"isSuccess\":")]
    [InlineData("{")]
    public void ATruncatedPayloadIsRejected(string payload)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result<int>>(payload, Options));
    }

    [Fact]
    public void AWrongTypedValueIsRejected()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Result<int>>("{\"isSuccess\":true,\"value\":\"forty two\"}", Options));
    }

    [Fact]
    public void ADuplicateValueTakesTheLastOneAndStaysASuccess()
    {
        // System.Text.Json allows duplicate properties by default. What matters
        // is that the outcome is a well-formed result rather than a half-read one.
        var result = JsonSerializer.Deserialize<Result<int>>(
            "{\"isSuccess\":true,\"value\":1,\"value\":42}", Options);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
    }

    private const string DeniedError = "{\"code\":\"DENIED\",\"message\":\"no\"}";

    [Theory]
    [InlineData("{\"isSuccess\":true,\"value\":1,\"error\":" + DeniedError + "}")]
    [InlineData("{\"error\":" + DeniedError + ",\"isSuccess\":true,\"value\":1}")]
    [InlineData("{\"isSuccess\":true,\"value\":1,\"error\":{}}")]
    [InlineData("{\"isSuccess\":false,\"error\":" + DeniedError + ",\"isSuccess\":true,\"value\":7}")]
    [InlineData("{\"isSuccess\":true,\"value\":7,\"isSuccess\":false,\"error\":" + DeniedError + "}")]
    [InlineData("{\"isSuccess\":true,\"isSuccess\":true,\"value\":7}")]
    [InlineData("{\"isSuccess\":false,\"error\":" + DeniedError + ",\"IsSuccess\":true,\"value\":7}")]
    public void AContradictoryPayloadIsRejected(string payload)
    {
        // Each of these used to come back as whatever the last isSuccess said,
        // with the error dropped when that was true. Another reader of the same
        // bytes, one that takes the first isSuccess or treats a present error as
        // a failure, would disagree with Verdict about what the sender meant.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result<int>>(payload, Options));
    }

    [Theory]
    [InlineData("{\"isSuccess\":true,\"error\":" + DeniedError + "}")]
    [InlineData("{\"error\":" + DeniedError + ",\"isSuccess\":true}")]
    [InlineData("{\"isSuccess\":true,\"error\":{}}")]
    [InlineData("{\"isSuccess\":false,\"error\":" + DeniedError + ",\"isSuccess\":true}")]
    [InlineData("{\"isSuccess\":true,\"isSuccess\":false,\"error\":" + DeniedError + "}")]
    [InlineData("{\"isSuccess\":true,\"isSuccess\":true}")]
    [InlineData("{\"isSuccess\":false,\"error\":" + DeniedError + ",\"IsSuccess\":true}")]
    public void AContradictoryNonGenericPayloadIsRejected(string payload)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result>(payload, Options));
    }

    [Theory]
    [InlineData("{\"isSuccess\":false,\"error\":{\"code\":\"FIRST\",\"message\":\"1\"},\"error\":{\"code\":\"SECOND\",\"message\":\"2\"}}")]
    [InlineData("{\"isSuccess\":false,\"error\":{\"code\":\"FIRST\",\"message\":\"1\"},\"Error\":{\"code\":\"SECOND\",\"message\":\"2\"}}")]
    [InlineData("{\"isSuccess\":false,\"error\":{\"code\":\"FIRST\",\"message\":\"m\",\"code\":\"SECOND\"}}")]
    [InlineData("{\"isSuccess\":false,\"error\":{\"code\":\"FIRST\",\"message\":\"m\",\"Code\":\"SECOND\"}}")]
    [InlineData("{\"isSuccess\":false,\"error\":{\"code\":\"C\",\"message\":\"first\",\"message\":\"second\"}}")]
    public void ARepeatedErrorCodeOrMessageIsRejected(string payload)
    {
        // The last one used to win, so a reader that takes the first saw a
        // different error code or message in the same bytes.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result<int>>(payload, Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result>(payload, Options));
    }

    [Theory]
    [InlineData("{\"code\":\"FIRST\",\"message\":\"m\",\"code\":\"SECOND\"}")]
    [InlineData("{\"code\":\"C\",\"message\":\"first\",\"Message\":\"second\"}")]
    public void ARepeatedCodeOrMessageInABareErrorIsRejected(string payload)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Error>(payload, Options));
    }

    [Fact]
    public void ANestedPropertyWithTheSameNameIsNotARepeat()
    {
        // What System.Text.Json wrote for an Error before any Verdict converter
        // was registered: the exception is an object with its own Message.
        var result = JsonSerializer.Deserialize<Result<int>>(
            "{\"isSuccess\":false,\"error\":{\"Code\":\"C\",\"Message\":\"m\",\"Exception\":{\"Message\":\"inner\"}}}",
            Options);

        Assert.Equal("C", result.Error.Code);
        Assert.Equal("m", result.Error.Message);
    }

    [Fact]
    public void AFailureThatAlsoCarriesAValueStaysAFailure()
    {
        // Not a contradiction that can turn into a success, so it is left as it
        // was: the value is read, type-checked and dropped.
        var result = JsonSerializer.Deserialize<Result<int>>(
            "{\"isSuccess\":false,\"value\":42,\"error\":" + DeniedError + "}", Options);

        Assert.True(result.IsFailure);
        Assert.Equal("DENIED", result.Error.Code);
    }

    [Fact]
    public void ADeeplyNestedValueIsRejectedRatherThanCrashing()
    {
        var nested = new string('[', 200) + new string(']', 200);

        Assert.ThrowsAny<JsonException>(() =>
            JsonSerializer.Deserialize<Result<int>>(
                $"{{\"isSuccess\":true,\"value\":{nested}}}", Options));
    }

    [Fact]
    public void AValidPayloadStillRoundTrips()
    {
        // The fix must not make well-formed payloads fail.
        foreach (var original in new[] { Result<int>.Success(42), Result<int>.Failure("E_CODE", "m") })
        {
            var json = JsonSerializer.Serialize(original, Options);
            var restored = JsonSerializer.Deserialize<Result<int>>(json, Options);

            Assert.Equal(original.IsSuccess, restored.IsSuccess);
            if (original.IsSuccess)
            {
                Assert.Equal(original.Value, restored.Value);
            }
            else
            {
                Assert.Equal(original.Error.Code, restored.Error.Code);
            }
        }
    }

    private static JsonSerializerOptions WriterOptions(string registration) => registration switch
    {
        "factory" => VerdictJsonExtensions.CreateVerdictJsonOptions(),
        "factory with exception details" => VerdictJsonExtensions.CreateVerdictJsonOptions(includeExceptionDetails: true),
        "closed generics" => new JsonSerializerOptions()
            .AddVerdictConverter<int>()
            .AddVerdictConverter<string>()
            .AddVerdictResultConverter(),
        _ => throw new ArgumentOutOfRangeException(nameof(registration)),
    };

    [Theory]
    [InlineData("factory")]
    [InlineData("factory with exception details")]
    [InlineData("closed generics")]
    public void EverythingTheWritersEmitStillReadsBack(string registration)
    {
        var options = WriterOptions(registration);

        // The reader got stricter three times over: no error on a success, one
        // isSuccess, a bounded code. None of that may reject what Verdict writes.
        var withException = Error.FromException(new InvalidOperationException("boom"), "DB_DOWN", sanitize: true);
        var longestCode = new Error(new string('C', 256), "m");

        foreach (var original in new[]
        {
            Result<int>.Success(42),
            Result<int>.Failure("E_CODE", "m"),
            Result<int>.Failure(withException),
            Result<int>.Failure(longestCode),
        })
        {
            var restored = JsonSerializer.Deserialize<Result<int>>(JsonSerializer.Serialize(original, options), options);

            Assert.Equal(original.IsSuccess, restored.IsSuccess);
            if (original.IsSuccess)
            {
                Assert.Equal(original.Value, restored.Value);
            }
            else
            {
                Assert.Equal(original.Error.Code, restored.Error.Code);
                Assert.Equal(original.Error.Message, restored.Error.Message);
            }
        }

        var nullValue = JsonSerializer.Deserialize<Result<string>>(
            JsonSerializer.Serialize(Result<string>.Success(null!), options), options);
        Assert.True(nullValue.IsSuccess);
        Assert.Null(nullValue.Value);

        foreach (var original in new[]
        {
            Result.Success(),
            Result.Failure("E_CODE", "m"),
            Result.Failure(withException),
            Result.Failure(longestCode),
        })
        {
            var restored = JsonSerializer.Deserialize<Result>(JsonSerializer.Serialize(original, options), options);

            Assert.Equal(original.IsSuccess, restored.IsSuccess);
            if (original.IsFailure)
            {
                Assert.Equal(original.Error.Code, restored.Error.Code);
                Assert.Equal(original.Error.Message, restored.Error.Message);
            }
        }
    }
}

public class ErrorCodeControlCharacterTests
{
    private static readonly JsonSerializerOptions Options =
        VerdictJsonExtensions.CreateVerdictJsonOptions();

    [Theory]
    [InlineData("A\\r\\n2026-11-12 ERROR forged line")]
    [InlineData("A\\nB")]
    [InlineData("A\\u2028B")]
    public void AnErrorCodeWithAControlCharacterIsRejected(string escapedCode)
    {
        var payload = "{\"isSuccess\":false,\"error\":{\"code\":\"" + escapedCode + "\",\"message\":\"m\"}}";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result<int>>(payload, Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Error>(
            "{\"code\":\"" + escapedCode + "\",\"message\":\"m\"}", Options));
    }

    private static string FailureWithCodeOfLength(int length) =>
        "{\"isSuccess\":false,\"error\":" + ErrorWithCodeOfLength(length) + "}";

    private static string ErrorWithCodeOfLength(int length) =>
        "{\"code\":\"" + new string('A', length) + "\",\"message\":\"m\"}";

    [Theory]
    [InlineData(257)]
    [InlineData(5_000_000)]
    public void AnOversizedErrorCodeIsRejected(int length)
    {
        // The message is cut to 4,096 characters at construction. The code was
        // kept whole, so a 5 MB code went into every log line and problem
        // document built from the error.
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Result<int>>(FailureWithCodeOfLength(length), Options));
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Result>(FailureWithCodeOfLength(length), Options));
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Error>(ErrorWithCodeOfLength(length), Options));
    }

    [Theory]
    [InlineData("\\u0041", 256, true)]
    [InlineData("\\u0041", 257, false)]
    [InlineData("\\uD83D\\uDE00", 128, true)]
    [InlineData("\\uD83D\\uDE00", 129, false)]
    [InlineData("\U0001F600", 128, true)]
    [InlineData("\U0001F600", 129, false)]
    [InlineData("\u4e2d", 256, true)]
    [InlineData("\u4e2d", 257, false)]
    public void TheCodeBoundCountsCharactersHoweverTheyAreWritten(string unit, int count, bool accepted)
    {
        // The bound is 256 UTF-16 code units of the decoded code. The reader
        // refuses anything over 1,536 bytes of JSON text before decoding it,
        // which is 256 units at six bytes each, the longest a unit can be
        // written. So an escaped code at the bound has to be accepted.
        var code = string.Concat(Enumerable.Repeat(unit, count));
        var payload = "{\"code\":\"" + code + "\",\"message\":\"m\"}";

        if (accepted)
        {
            Assert.Equal(256, JsonSerializer.Deserialize<Error>(payload, Options).Code.Length);
        }
        else
        {
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Error>(payload, Options));
        }
    }

    [Fact]
    public void AnErrorCodeAtTheBoundIsAccepted()
    {
        var result = JsonSerializer.Deserialize<Result<int>>(FailureWithCodeOfLength(256), Options);

        Assert.True(result.IsFailure);
        Assert.Equal(256, result.Error.Code.Length);
    }
}
