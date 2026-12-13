using Backend.Extensions;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Exceptions;

internal static class ProblemDetailsWriter {
    public async static Task WriteAsync(HttpContext httpContext, ProblemDetails problemDetails, CancellationToken cancellationToken)
    {
        int statusCode = problemDetails.Status ?? throw new InvalidOperationException(Resources.ErrorProblemDetailsStatusMissing);
        problemDetails.Instance ??= httpContext.Request.Path;

        httpContext.Response.StatusCode = statusCode;

        var env = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();
        SecurityHeaders.Apply(httpContext, env.IsDevelopment());

        if (httpContext.Request.Headers.ContainsKey("Origin"))
        {
            var corsPolicyProvider = httpContext.RequestServices.GetRequiredService<ICorsPolicyProvider>();
            var corsService = httpContext.RequestServices.GetRequiredService<ICorsService>();
            var policy = await corsPolicyProvider.GetPolicyAsync(httpContext, "Frontend");
            if (policy is not null)
            {
                var corsResult = corsService.EvaluatePolicy(httpContext, policy);
                corsService.ApplyResult(corsResult, httpContext.Response);
            }
        }

        await httpContext.Response.WriteAsJsonAsync(problemDetails, options: null, contentType: "application/problem+json", cancellationToken);
    }
}