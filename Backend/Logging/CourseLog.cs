namespace Backend.Logging;

internal static partial class CourseLog {
    [LoggerMessage(
        EventId = 8002,
        Level = LogLevel.Information,
        Message = "User {UserId} created course {CourseId}")]
    public static partial void CourseCreated(this ILogger logger, uint userId, uint courseId);

    [LoggerMessage(
        EventId = 8003,
        Level = LogLevel.Information,
        Message = "User {UserId} updated course {CourseId}")]
    public static partial void CourseUpdated(this ILogger logger, uint userId, uint courseId);

    [LoggerMessage(
        EventId = 8004,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted course {CourseId}")]
    public static partial void CourseDeleted(this ILogger logger, uint userId, uint courseId);

    [LoggerMessage(
        EventId = 8005,
        Level = LogLevel.Information,
        Message = "User {UserId} updated instructors for course {CourseId} (Count: {InstructorCount})")]
    public static partial void CourseInstructorsUpdated(this ILogger logger, uint userId, uint courseId, int instructorCount);

    [LoggerMessage(
        EventId = 8006,
        Level = LogLevel.Warning,
        Message = "Rejected instructor update for course {CourseId} by user {UserId}: one or more user IDs are invalid or lack instructor privileges")]
    public static partial void InvalidCourseInstructorsUpdate(this ILogger logger, uint userId, uint courseId);
}