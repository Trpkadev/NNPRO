namespace Backend.Services.Interfaces;

public enum CourseAuthorizationResult {
    Allowed,
    UserNotFound,
    CourseNotFound,
    Forbidden
}

public interface ICourseAuthorization {
    Task<CourseAuthorizationResult> CheckAccessAsync(uint courseId, CancellationToken ct);

    Task<CourseAuthorizationResult> CheckManageAsync(uint courseId, CancellationToken ct);

    Task EnsureCanAccessAsync(uint courseId, CancellationToken ct);

    Task EnsureCanManageAsync(uint courseId, CancellationToken ct);

    Task EnsureCanAccessSectionAsync(uint sectionId, CancellationToken ct);

    Task EnsureCanManageSectionAsync(uint sectionId, CancellationToken ct);

    Task EnsureCanAccessLessonAsync(uint lessonId, CancellationToken ct);

    Task EnsureCanManageLessonAsync(uint lessonId, CancellationToken ct);

    Task EnsureCanManageQuizAsync(uint quizId, CancellationToken ct);

    Task EnsureCanManageQuestionAsync(uint questionId, CancellationToken ct);

    Task EnsureSectionBelongsToCourseAsync(uint sectionId, uint courseId, CancellationToken ct);

    Task EnsureQuizBelongsToCourseAsync(uint quizId, uint courseId, CancellationToken ct);
}