namespace Backend.Logging;

internal static partial class Log {
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Debug,
        Message = "HTTP action {ActionName} invoked by user {UserId} (TraceId: {TraceId})")]
    public static partial void EndpointInvoked(this ILogger logger, string actionName, uint userId, string traceId);
}