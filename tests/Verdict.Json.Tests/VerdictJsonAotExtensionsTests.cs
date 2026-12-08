using System;
using System.Text.Json;
using Verdict.Json;
using Xunit;

namespace Verdict.Json.Tests;

/// <summary>
/// <c>AddVerdictResultConverter</c> was the one registration helper that left
/// <see cref="Error"/> to System.Text.Json's own object serialiser, which writes
/// every public property, <see cref="Error.Exception"/> included.
/// </summary>
public class VerdictJsonAotExtensionsTests
{
    private const string Secret = "Server=db01;Password=hunter2";

    private const string SanitisedError =
        "{\"code\":\"UNHANDLED_EXCEPTION\",\"message\":\"An error occurred.\"}";

    private static JsonSerializerOptions ResultConverterOnly() =>
        new JsonSerializerOptions().AddVerdictResultConverter();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddVerdictResultConverterWritesABareErrorThroughTheErrorConverter(bool thrown)
    {
        var error = TestErrors.Sanitised(Secret, thrown);

        var json = JsonSerializer.Serialize(error, ResultConverterOnly());

        // The exact text, lower case names included, is what the Verdict converter
        // writes. Anything else means the object serialiser handled the Error.
        Assert.Equal(SanitisedError, json);
        Assert.DoesNotContain("hunter2", json);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddVerdictResultConverterCoversAnErrorPropertyOnAnotherType(bool thrown)
    {
        var holder = new ErrorHolder { Error = TestErrors.Sanitised(Secret, thrown) };

        var json = JsonSerializer.Serialize(holder, ResultConverterOnly());

        Assert.Equal("{\"Error\":" + SanitisedError + "}", json);
    }

    [Fact]
    public void AddVerdictResultConverterReadsABareErrorThroughTheErrorConverter()
    {
        var options = ResultConverterOnly();

        var error = JsonSerializer.Deserialize<Error>("{\"code\":\"DENIED\",\"message\":\"no\"}", options);

        // Without the converter the object serialiser cannot set the get-only
        // properties and returns default(Error), so the checks on a code read
        // from JSON never ran.
        Assert.Equal("DENIED", error.Code);
        Assert.Equal("no", error.Message);
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Error>("{\"code\":\"A\\nB\",\"message\":\"m\"}", options));
    }

    [Fact]
    public void TheAotRegistrationsRejectAContradictoryPayload()
    {
        var options = new JsonSerializerOptions().AddVerdictConverter<int>().AddVerdictResultConverter();
        const string error = "{\"code\":\"DENIED\",\"message\":\"no\"}";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result<int>>(
            "{\"isSuccess\":true,\"value\":1,\"error\":" + error + "}", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Result>(
            "{\"isSuccess\":true,\"error\":" + error + "}", options));
    }

    private sealed class ErrorHolder
    {
        public Error Error { get; set; }
    }
}

/// <summary>
/// An <see cref="Error"/> handed to System.Text.Json with no Verdict converter at
/// all, which is what <c>Results.BadRequest(result.Error)</c> does.
/// </summary>
public class ErrorWithoutVerdictConvertersTests
{
    private const string Secret = "Server=db01;Password=hunter2";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABareErrorDoesNotSerialiseItsException(bool thrown)
    {
        var error = TestErrors.Sanitised(Secret, thrown);

        // A thrown exception has a TargetSite, which System.Text.Json refuses to
        // write, so before the fix this call threw NotSupportedException. An
        // exception that was never thrown serialised whole, message included.
        var json = JsonSerializer.Serialize(error);

        Assert.Equal("{\"Code\":\"UNHANDLED_EXCEPTION\",\"Message\":\"An error occurred.\"}", json);
        Assert.DoesNotContain("hunter2", json);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABareErrorDoesNotSerialiseItsExceptionWithWebDefaults(bool thrown)
    {
        var error = TestErrors.Sanitised(Secret, thrown);

        var json = JsonSerializer.Serialize(error, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Equal("{\"code\":\"UNHANDLED_EXCEPTION\",\"message\":\"An error occurred.\"}", json);
    }

    [Fact]
    public void TheExceptionIsStillOnTheErrorForCallersWhoWantIt()
    {
        var error = TestErrors.Sanitised(Secret, thrown: true);

        Assert.IsType<InvalidOperationException>(error.Exception);
        Assert.Equal(Secret, error.Exception!.Message);
    }
}

internal static class TestErrors
{
    /// <summary>
    /// A sanitised error whose exception carries <paramref name="secret"/>, either
    /// built and never thrown, or thrown and caught.
    /// </summary>
    public static Error Sanitised(string secret, bool thrown)
    {
        if (!thrown)
        {
            return Error.FromException(new InvalidOperationException(secret), sanitize: true);
        }

        try
        {
            throw new InvalidOperationException(secret);
        }
        catch (InvalidOperationException exception)
        {
            return Error.FromException(exception, sanitize: true);
        }
    }
}
