using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Verdict.AspNetCore.Tests;

/// <summary>
/// An endpoint typed <c>Result&lt;object&gt;</c> that returned a failed inner result
/// used to answer 200 with the failure serialised as the body.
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
}
