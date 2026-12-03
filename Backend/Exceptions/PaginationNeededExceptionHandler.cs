using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Exceptions;

public class PaginationNeededExceptionHandler : IExceptionHandler {
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not PaginationNeededException)
            return false;

        var problemDetails = new ProblemDetails {
            Status = StatusCodes.Status400BadRequest,
            Title = Resources.ErrorPaginationRequired,
            Detail = Resources.ErrorPaginationRequired
        };

        await ProblemDetailsWriter.WriteAsync(httpContext, problemDetails, cancellationToken);

        return true;
    }
}