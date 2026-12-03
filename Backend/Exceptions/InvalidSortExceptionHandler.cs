using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Exceptions;

public class InvalidSortExceptionHandler : IExceptionHandler {
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not InvalidSortException typedException)
            return false;

        string title = string.Format(Resources.ErrorInvalidSort, typedException.SortBy);
        var problemDetails = new ProblemDetails {
            Status = StatusCodes.Status400BadRequest,
            Title = title,
            Detail = title
        };

        await ProblemDetailsWriter.WriteAsync(httpContext, problemDetails, cancellationToken);

        return true;
    }
}