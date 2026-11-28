namespace Backend.Logging;

internal static partial class LessonLog {
    [LoggerMessage(
        EventId = 6002,
        Level = LogLevel.Information,
        Message = "User {UserId} created lesson {LessonId} in section {SectionId}")]
    public static partial void LessonCreated(this ILogger logger, uint userId, uint lessonId, uint sectionId);

    [LoggerMessage(
        EventId = 6003,
        Level = LogLevel.Information,
        Message = "User {UserId} updated lesson {LessonId} (SectionId: {SectionId})")]
    public static partial void LessonUpdated(this ILogger logger, uint userId, uint lessonId, uint sectionId);

    [LoggerMessage(
        EventId = 6004,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted lesson {LessonId}")]
    public static partial void LessonDeleted(this ILogger logger, uint userId, uint lessonId);

    [LoggerMessage(
        EventId = 6005,
        Level = LogLevel.Information,
        Message = "Student {StudentId} updated progress for lesson {LessonId} (Completed: {IsCompleted})")]
    public static partial void LessonProgressUpdated(this ILogger logger, uint studentId, uint lessonId, bool isCompleted);

    [LoggerMessage(
        EventId = 6006,
        Level = LogLevel.Information,
        Message = "User {UserId} added attachment {AttachmentId} to lesson {LessonId}")]
    public static partial void AttachmentAdded(this ILogger logger, uint userId, uint attachmentId, uint lessonId);

    [LoggerMessage(
        EventId = 6007,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted attachment {AttachmentId} from lesson {LessonId}")]
    public static partial void AttachmentDeleted(this ILogger logger, uint userId, uint attachmentId, uint lessonId);
}