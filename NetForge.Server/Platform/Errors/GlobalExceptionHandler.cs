using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace NetForge.Server.Platform.Errors;

/// <summary>
/// Translates every unhandled exception into an RFC 7807 ProblemDetails response.
/// Registered via AddExceptionHandler + UseExceptionHandler in Program.cs.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var error = Map(exception);

        if (error.Status >= 500 && exception is not DomainException)
            logger.LogError(exception, "Unhandled exception");
        else
            logger.LogWarning("Handled {Code}: {Message}", error.Code, exception.Message);

        httpContext.Response.StatusCode = error.Status;

        var problem = new ProblemDetails
        {
            Status = error.Status,
            Title = ReasonPhrases.GetReasonPhrase(error.Status) is { Length: > 0 } phrase ? phrase : "Error",
            Detail = error.Detail,
            Instance = httpContext.Request.Path,
        }; // no Type: the framework fills in the one of the status
        problem.Extensions["code"] = error.Code;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        if (error.Errors is not null)
            problem.Extensions["errors"] = error.Errors;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem,
        });
    }

    private static ErrorInfo Map(Exception exception) => exception switch
    {
        DomainException d => new(d.Status, d.Code, d.Message, d.Errors),
        // Optimistic concurrency (§6.22): surface a standard 409 the FE can recover from.
        DbUpdateConcurrencyException => new(StatusCodes.Status409Conflict, "CONCURRENCY_CONFLICT",
            "This record was changed by someone else. Refresh and try again.", null),
        // A body or parameter minimal APIs could not bind (malformed JSON, an enum value it doesn't know, a
        // route value of the wrong type). ThrowOnBadRequest routes it here; left alone it is a 400 with an
        // empty body — no message, no traceId, nothing to say which field the client got wrong.
        BadHttpRequestException bad => new(
            bad.StatusCode is >= 400 and < 500 ? bad.StatusCode : StatusCodes.Status400BadRequest,
            "MALFORMED_REQUEST", bad.Message, null),
        _ => new(StatusCodes.Status500InternalServerError, "INTERNAL_ERROR",
            "An unexpected error occurred.", null),
    };

    private readonly record struct ErrorInfo(
        int Status, string Code, string Detail, IReadOnlyDictionary<string, string[]>? Errors);
}
