namespace Backend.Logging;

internal static partial class SectionLog {
    [LoggerMessage(
        EventId = 4002,
        Level = LogLevel.Information,
        Message = "User {UserId} created section {SectionId} in course {CourseId}")]
    public static partial void SectionCreated(this ILogger logger, uint userId, uint sectionId, uint courseId);

    [LoggerMessage(
        EventId = 4003,
        Level = LogLevel.Information,
        Message = "User {UserId} updated section {SectionId} (CourseId: {CourseId})")]
    public static partial void SectionUpdated(this ILogger logger, uint userId, uint sectionId, uint courseId);

    [LoggerMessage(
        EventId = 4004,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted section {SectionId} from course {CourseId}")]
    public static partial void SectionDeleted(this ILogger logger, uint userId, uint sectionId, uint courseId);
}