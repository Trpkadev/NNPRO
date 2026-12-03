using Microsoft.AspNetCore.Mvc;

namespace Backend.Exceptions;

internal static class ProblemDetailsWriter {
    public async static Task WriteAsync(HttpContext httpContext, ProblemDetails problemDetails, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = problemDetails.Status ?? throw new InvalidOperationException(Resources.ErrorProblemDetailsStatusMissing);
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
    }
}