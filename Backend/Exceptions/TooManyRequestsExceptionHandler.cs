using System.Globalization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Exceptions;

public sealed class TooManyRequestsExceptionHandler : IExceptionHandler {
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not TooManyRequestsException tooManyRequests)
            return false;

        if (tooManyRequests.RetryAfter is {} retryAfter)
            httpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        var problemDetails = new ProblemDetails {
            Status = StatusCodes.Status429TooManyRequests,
            Title = Resources.TooManyRequestsTitle,
            Detail = exception.Message
        };

        await ProblemDetailsWriter.WriteAsync(httpContext, problemDetails, cancellationToken);

        return true;
    }
}