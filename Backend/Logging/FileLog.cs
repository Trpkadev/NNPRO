namespace Backend.Logging;

internal static partial class FileLog {
    [LoggerMessage(
        EventId = 11000,
        Level = LogLevel.Information,
        Message = "User {UserId} uploaded file {FileId} ({SizeBytes} bytes).")]
    public static partial void StoredFileUploaded(this ILogger logger, uint userId, uint fileId, long sizeBytes);

    [LoggerMessage(
        EventId = 11001,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted file {FileId}.")]
    public static partial void StoredFileDeleted(this ILogger logger, uint userId, uint fileId);

    [LoggerMessage(
        EventId = 11002,
        Level = LogLevel.Warning,
        Message = "Failed to delete physical file {FileId} at '{FullPath}'.")]
    public static partial void StoredFilePhysicalDeleteFailed(this ILogger logger, Exception exception, uint fileId, string fullPath);
}