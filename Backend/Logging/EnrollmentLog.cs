namespace Backend.Logging;

internal static partial class EnrollmentLog {
    [LoggerMessage(
        EventId = 7002,
        Level = LogLevel.Information,
        Message = "Student {StudentId} enrolled in course {CourseId} (EnrollmentId: {EnrollmentId})")]
    public static partial void StudentEnrolled(this ILogger logger, uint studentId, uint courseId, uint enrollmentId);

    [LoggerMessage(
        EventId = 7003,
        Level = LogLevel.Warning,
        Message = "Rejected enrollment of student {StudentId} into course {CourseId}: invalid access key")]
    public static partial void InvalidCourseAccessKey(this ILogger logger, uint studentId, uint courseId);

    [LoggerMessage(
        EventId = 7004,
        Level = LogLevel.Information,
        Message = "User {ActorUserId} force-enrolled student {StudentId} into course {CourseId} (EnrollmentId: {EnrollmentId})")]
    public static partial void StudentForceEnrolled(this ILogger logger, uint actorUserId, uint studentId, uint courseId, uint enrollmentId);

    [LoggerMessage(
        EventId = 7005,
        Level = LogLevel.Information,
        Message = "Student {StudentId} unenrolled from course {CourseId}")]
    public static partial void StudentUnenrolled(this ILogger logger, uint studentId, uint courseId);

    [LoggerMessage(
        EventId = 7006,
        Level = LogLevel.Information,
        Message = "User {ActorUserId} force-unenrolled student {StudentId} from course {CourseId}")]
    public static partial void StudentForceUnenrolled(this ILogger logger, uint actorUserId, uint studentId, uint courseId);
}