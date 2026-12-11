using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Exceptions;

public sealed class TooManyRequestsExceptionHandler : IExceptionHandler {
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not TooManyRequestsException)
            return false;

        var problemDetails = new ProblemDetails {
            Status = StatusCodes.Status429TooManyRequests,
            Title = Resources.TooManyRequestsTitle,
            Detail = exception.Message
        };

        await ProblemDetailsWriter.WriteAsync(httpContext, problemDetails, cancellationToken);

        return true;
    }
}