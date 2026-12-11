namespace Backend.Exceptions;

public sealed class TooManyRequestsException(string message) : Exception(message) {}