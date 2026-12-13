namespace Backend.Models.DTOs.Response;

public sealed record AdminUserCourseSummaryDto {
    public required uint Id { get; init; }
    public required string Title { get; init; }
    public required uint CompletedLessons { get; init; }
    public required uint TotalLessons { get; init; }
    public required decimal ProgressPercent { get; init; }
}

public sealed record AdminUserDetailsDto {
    public required uint Id { get; init; }
    public required string Username { get; init; }
    public required string Email { get; init; }
    public required string Role { get; init; }
    public required int EnrollmentCount { get; init; }
    public required int LessonProgressCount { get; init; }
    public required int QuizAttemptCount { get; init; }
    public required int ActiveSessionCount { get; init; }
    public required AdminSessionResponseDto[] Sessions { get; init; }
    public required AdminUserCourseSummaryDto[] EnrolledCourses { get; init; }
}