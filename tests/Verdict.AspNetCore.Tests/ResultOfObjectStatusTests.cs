using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Verdict.Json;
using Xunit;

namespace Verdict.AspNetCore.Tests;

/// <summary>
/// An endpoint typed <c>Result&lt;object&gt;</c> that returned a failed inner result
/// used to take the success path. With the Verdict.Json converters registered on
/// the HTTP JSON options it answered 200 with the failure serialised as the
/// body. With the stock options the boxed result could not be serialised and
/// the request ended in a 500, for a successful inner result as well.
/// </summary>
public class ResultOfObjectStatusTests
{
    private static readonly Error NotFound = new("NOT_FOUND", "no such order");

    // Passed explicitly so the test does not read the process-wide mappings.
    private static int Status(Error error) => error.Code == "NOT_FOUND" ? 404 : 500;

    [Fact]
    public void AFailedInnerResultAnswersItsOwnStatusAndNot200()
    {
        Result<object> outer = Result<int>.Failure(NotFound);

        var http = outer.ToHttpResult(errorStatusCodeMapper: Status);

        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(http).StatusCode);
    }

    [Fact]
    public async Task AnAsyncHandlerReturningAFailedInnerResultAnswersItsOwnStatus()
    {
        var outer = await HandleAsync();

        var http = outer.ToHttpResult(errorStatusCodeMapper: Status);

        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(http).StatusCode);

        static async Task<Result<object>> HandleAsync() => await GetOrderAsync();
        static Task<Result<int>> GetOrderAsync() => Task.FromResult(Result<int>.Failure(NotFound));
    }

    [Fact]
    public void ASuccessfulInnerResultAnswers200WithItsValueAsTheBody()
    {
        Result<object> outer = Result<int>.Success(42);

        var http = outer.ToHttpResult(errorStatusCodeMapper: Status);

        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(http).StatusCode);
        Assert.Equal(42, Assert.IsAssignableFrom<IValueHttpResult>(http).Value);
    }

    [Fact]
    public void TheMvcPathAnswersTheSameStatus()
    {
        Result<object> outer = Result<int>.Failure(NotFound);

        var action = outer.ToActionResult(errorStatusCodeMapper: Status);

        Assert.Equal(404, Assert.IsAssignableFrom<ObjectResult>(action.Result).StatusCode);
    }

    // The tests above read the status off the result object. These write the
    // response, which is where the stock options used to throw.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedInnerResultIsWrittenAsAProblemWithItsOwnStatus(bool withConverters)
    {
        Result<object> outer = Result<int>.Failure(NotFound);

        var (status, contentType, body) = await WriteAsync(
            outer.ToHttpResult(errorStatusCodeMapper: Status), withConverters);

        Assert.Equal(404, status);
        Assert.StartsWith("application/problem+json", contentType);
        Assert.DoesNotContain("isSuccess", body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASuccessfulInnerResultIsWrittenAsItsValue(bool withConverters)
    {
        Result<object> outer = Result<int>.Success(42);

        var (status, _, body) = await WriteAsync(
            outer.ToHttpResult(errorStatusCodeMapper: Status), withConverters);

        Assert.Equal(200, status);
        Assert.Equal("42", body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASuccessWithNoValueIsWrittenAs200WithAnEmptyBody(bool withConverters)
    {
        Result<object> outer = Result.Success();

        var (status, _, body) = await WriteAsync(
            outer.ToHttpResult(errorStatusCodeMapper: Status), withConverters);

        Assert.Equal(200, status);
        Assert.Equal(string.Empty, body);
    }

    private static async Task<(int Status, string? ContentType, string Body)> WriteAsync(
        IResult result, bool withConverters)
    {
        var collection = new ServiceCollection().AddLogging();
        if (withConverters)
        {
            collection.ConfigureHttpJsonOptions(options => options.SerializerOptions.AddVerdictConverters());
        }

        var context = new DefaultHttpContext { RequestServices = collection.BuildServiceProvider() };
        using var stream = new MemoryStream();
        context.Response.Body = stream;

        await result.ExecuteAsync(context);

        stream.Position = 0;
        using var reader = new StreamReader(stream);
        return (context.Response.StatusCode, context.Response.ContentType, await reader.ReadToEndAsync());
    }
}
