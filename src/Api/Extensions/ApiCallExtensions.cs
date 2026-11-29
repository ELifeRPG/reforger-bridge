using System.Globalization;
using Microsoft.Net.Http.Headers;
using ApiModels = ELifeRPG.BackendApiClient.Models;

namespace ELifeRPG.Bridge.Api.Extensions;

public static class ApiCallExtensions
{
    /// <summary>
    /// Runs a Kiota-generated Central API call and maps its one consistent failure shape
    /// (ApiModels.ProblemDetails) to Results.Problem, so each endpoint only needs to describe its own
    /// success mapping. Replaces the try/catch block that used to be duplicated at every call site.
    /// </summary>
    public static async Task<IResult> ExecuteAsync<T>(Func<Task<T>> call, Func<T, IResult> onSuccess)
    {
        T result;
        try
        {
            result = await call();
        }
        catch (ApiModels.ProblemDetails problem)
        {
            return ToProblem(problem);
        }

        return onSuccess(result);
    }

    /// <summary>
    /// Passes a Central API problem on to the mod, including <c>code</c> (e.g. insufficient_balance)
    /// and <c>retryable</c> when the Central API sets them, so the mod can tell a refusal from a
    /// conflict worth resending.
    ///
    /// A <c>Retry-After</c> header (a 429 from the phone lock screen, for one) is passed on as the
    /// header and also as <c>retryAfter</c> in the body, in seconds. The body copy is the one the mod
    /// can actually use: Enfusion's REST callback hands it the body, not the headers.
    /// </summary>
    public static IResult ToProblem(ApiModels.ProblemDetails problem)
    {
        var extensions = new Dictionary<string, object?>();
        if (problem.Code is { } code)
        {
            extensions["code"] = code;
        }

        if (problem.Retryable is { } retryable)
        {
            extensions["retryable"] = retryable;
        }

        var retryAfter = problem.ResponseHeaders
            .FirstOrDefault(header => string.Equals(header.Key, HeaderNames.RetryAfter, StringComparison.OrdinalIgnoreCase))
            .Value?.FirstOrDefault();
        if (int.TryParse(retryAfter, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            extensions["retryAfter"] = seconds;
        }

        var result = Results.Problem(
            title: problem.Title,
            detail: problem.Detail,
            statusCode: problem.ResponseStatusCode,
            extensions: extensions);

        return retryAfter is null ? result : new WithRetryAfter(result, retryAfter);
    }

    /// <summary>Sets the header, then lets the problem write itself as usual.</summary>
    private sealed class WithRetryAfter(IResult inner, string retryAfter) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.RetryAfter = retryAfter;
            return inner.ExecuteAsync(httpContext);
        }
    }
}
