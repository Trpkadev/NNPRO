using System.Diagnostics;
using Backend.Models.DTOs.Response;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Backend.Middleware;

public class ApiResponseWrapperFilter(TimeProvider timeProvider, IHostEnvironment environment) : IAsyncActionFilter {
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var stopwatch = environment.IsDevelopment() ? Stopwatch.StartNew() : null;
        var executedContext = await next();
        stopwatch?.Stop();

        if (executedContext.Result is not ObjectResult { Value: not null } objectResult || objectResult.StatusCode is < 200 or >= 300)
            return;

        var timestamp = timeProvider.GetUtcNow().UtcDateTime;
        long? executionTimeMs = stopwatch?.ElapsedMilliseconds;

        if (objectResult.Value is IApiResponseWrapper existingWrapper)
        {
            existingWrapper.Metadata ??= new Metadata();
            existingWrapper.Metadata.ServerInfo = CreateServerMetadata(timestamp, executionTimeMs);
            return;
        }

        var valueType = objectResult.Value.GetType();
        var wrapperType = typeof(Wrapper<>).MakeGenericType(valueType);
        var metadata = new Metadata { ServerInfo = CreateServerMetadata(timestamp, executionTimeMs) };

        object wrappedValue = Activator.CreateInstance(wrapperType, objectResult.Value, metadata) ?? throw new InvalidOperationException(string.Format(Resources.ErrorResponseWrapperCreationFailed, valueType));

        executedContext.Result = new ObjectResult(wrappedValue) {
            ContentTypes = objectResult.ContentTypes,
            DeclaredType = objectResult.DeclaredType,
            StatusCode = objectResult.StatusCode
        };
    }

    private static ServerMetadata CreateServerMetadata(DateTimeOffset timestamp, long? executionTimeMs) => new() {
        Timestamp = timestamp,
        ExecutionTimeMs = executionTimeMs
    };
}