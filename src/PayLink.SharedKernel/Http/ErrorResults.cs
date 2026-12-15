using Microsoft.AspNetCore.Http;
using PayLink.SharedKernel.Results;

namespace PayLink.SharedKernel.Http;

/// <summary>
/// Turns an <see cref="Error"/> into an RFC 7807 problem response. Every failure the API returns
/// has the same shape: <c>{ "status": 422, "title": "INSUFFICIENT_FUNDS", "detail": "...", "code": "INSUFFICIENT_FUNDS" }</c>.
/// </summary>
public static class ErrorResults
{
    public static IResult ToProblem(this Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Microsoft.AspNetCore.Http.Results.Problem(
            title: error.Code,
            detail: error.Message,
            statusCode: StatusCode(error.Kind),
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }

    /// <summary>200 with the value, or the problem response.</summary>
    public static IResult ToHttp<T>(this Result<T> result) =>
        result.IsSuccess ? Microsoft.AspNetCore.Http.Results.Ok(result.Value) : result.Error.ToProblem();

    /// <summary>204, or the problem response.</summary>
    public static IResult ToHttp(this Result result) =>
        result.IsSuccess ? Microsoft.AspNetCore.Http.Results.NoContent() : result.Error.ToProblem();

    public static int StatusCode(ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => StatusCodes.Status400BadRequest,
        ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        ErrorKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status422UnprocessableEntity,
    };
}
