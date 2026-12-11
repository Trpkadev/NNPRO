namespace Backend.Exceptions;

public sealed class TooManyRequestsException(string message, TimeSpan? retryAfter = null) : Exception(message) {
    public TimeSpan? RetryAfter { get; } = retryAfter;
}